using System.IO;

namespace Overshoot;

/// <summary>A whole course as plain data: what a save holds and what a late joiner is sent.</summary>
public sealed class CourseState
{
	const byte Format = 1;
	const int MaxId = 1 << 30, MaxGround = 1 << 20, MaxHidden = 1 << 16;
	public string Preset { get; init; } = "";
	public int Revision { get; init; }
	public int NextId { get; init; } = 1;
	public Piece[] Pieces { get; init; } = Array.Empty<Piece>();
	/// <summary>Vertex and steps away from the preset.</summary>
	public (int Vertex, short Steps)[] Ground { get; init; } = Array.Empty<(int, short)>();
	public int[] Hidden { get; init; } = Array.Empty<int>();

	public static CourseState Capture( Course course ) => new()
	{
		Preset = course.Preset.Key,
		Revision = course.Revision,
		NextId = course.NextId,
		Pieces = course.Pieces.Values.OrderBy( p => p.Id ).ToArray(),
		Ground = course.Ground.Edits.OrderBy( e => e.Key ).Select( e => (e.Key, e.Value) ).ToArray(),
		Hidden = course.HiddenScenery.Order().ToArray()
	};

	byte[] Raw( bool counters = true )
	{
		using var stream = new MemoryStream();
		using var w = new BinaryWriter( stream );
		w.Write( Format );
		w.Write( Preset );
		w.Write( counters ? Revision : 0 );
		w.Write( counters ? NextId : 0 );
		w.Write( Pieces.Length );
		foreach ( var p in Pieces )
		{
			w.Write( p.Id );
			w.Write( (byte)p.Kind );
			w.Write( p.Mount );
			w.Write( p.Position.x ); w.Write( p.Position.y ); w.Write( p.Position.z );
			w.Write( p.Rotation.x ); w.Write( p.Rotation.y ); w.Write( p.Rotation.z ); w.Write( p.Rotation.w );
		}
		w.Write( Ground.Length );
		foreach ( var (vertex, steps) in Ground ) { w.Write( vertex ); w.Write( steps ); }
		w.Write( Hidden.Length );
		foreach ( int i in Hidden ) w.Write( i );
		w.Flush();
		return stream.ToArray();
	}

	public byte[] Encode() => Blob.Pack( Raw() );

	/// <summary>The same for two courses with the same parts, ground and scenery, however they got there.</summary>
	public static ulong Hash( Course course ) => Blob.Hash( Capture( course ).Raw( false ) );

	/// <summary>Null for a damaged payload. Values are only checked against the world in <see cref="Build"/>.</summary>
	public static CourseState Decode( byte[] packed )
	{
		var raw = Blob.Unpack( packed );
		if ( raw == null ) return null;
		try
		{
			using var r = new BinaryReader( new MemoryStream( raw ) );
			if ( r.ReadByte() != Format ) return null;
			var preset = r.ReadString();
			int revision = r.ReadInt32(), next = r.ReadInt32();
			// Check each count against the bytes that are really there before allocating.
			int Count( int limit, int size )
			{
				int n = r.ReadInt32();
				if ( n < 0 || n > limit || (long)n * size > raw.Length - r.BaseStream.Position ) throw new InvalidDataException();
				return n;
			}
			var pieces = new Piece[Count( 1 << 16, 37 )];
			for ( int i = 0; i < pieces.Length; i++ )
			{
				int id = r.ReadInt32();
				var kind = (PieceKind)r.ReadByte();
				int mount = r.ReadInt32();
				var at = new Vector3( r.ReadSingle(), r.ReadSingle(), r.ReadSingle() );
				pieces[i] = new Piece( id, kind, at, new Rotation( r.ReadSingle(), r.ReadSingle(), r.ReadSingle(), r.ReadSingle() ), mount );
			}
			var ground = new (int, short)[Count( MaxGround, 6 )];
			for ( int i = 0; i < ground.Length; i++ ) ground[i] = (r.ReadInt32(), r.ReadInt16());
			var hidden = new int[Count( MaxHidden, 4 )];
			for ( int i = 0; i < hidden.Length; i++ ) hidden[i] = r.ReadInt32();
			if ( revision < 0 || next < 1 || next > MaxId || preset.Length > 32 || r.BaseStream.Position != raw.Length ) return null;
			return new CourseState { Preset = preset, Revision = revision, NextId = next, Pieces = pieces, Ground = ground, Hidden = hidden };
		}
		catch ( Exception ) { return null; }
	}

	/// <summary>Rebuild the course. Anything that no longer fits this world is left out and counted, never fatal.</summary>
	public Course Build( WorldPreset preset, out int dropped )
	{
		var course = new Course( preset );
		float edge = course.Ground.Extent;
		var kept = new Dictionary<int, Piece>();
		foreach ( var p in Pieces )
		{
			if ( kept.Count >= Course.MaxPieces || p.Id < 1 || p.Id >= MaxId || p.Mount < 0 || p.Mount == p.Id || !PieceInfo.Known( p.Kind ) || !p.Finite ) continue;
			var q = p.Rotation;
			if ( MathF.Abs( q.x * q.x + q.y * q.y + q.z * q.z + q.w * q.w - 1 ) > .01f || p.Position.Length > 1e6f ) continue;
			var b = Solids.Bounds( p );
			if ( b.Mins.x < -edge || b.Mins.y < -edge || b.Maxs.x > edge || b.Maxs.y > edge || b.Maxs.z > preset.Ceiling || b.Maxs.z < preset.KillZ + 100 ) continue;
			kept.TryAdd( p.Id, p );
		}
		// A strip whose ramp was dropped would hang in the air.
		for ( bool again = true; again; )
		{
			again = false;
			foreach ( var p in kept.Values.Where( p => p.Mount != 0 && !kept.ContainsKey( p.Mount ) ).ToArray() ) again |= kept.Remove( p.Id );
		}
		var land = new Dictionary<int, short>();
		foreach ( var (vertex, steps) in Ground )
		{
			if ( (uint)vertex >= course.Ground.Vertices || steps == 0 ) continue;
			int across = course.Ground.Cells + 1;
			float height = course.Ground.Base( vertex % across, vertex / across ) + steps * Overshoot.Ground.Step;
			if ( height >= Overshoot.Ground.MinHeight - .01f && height <= Overshoot.Ground.MaxHeight + .01f ) land.TryAdd( vertex, steps );
		}
		var cleared = Hidden.Where( i => (uint)i < preset.Scenery.Count && preset.Scenery[i].Removable ).Distinct().ToArray();
		dropped = Pieces.Length - kept.Count + Ground.Length - land.Count + Hidden.Length - cleared.Length;
		course.Apply( new Change
		{
			Added = kept.Values.ToArray(), Hidden = cleared,
			Terrain = land.Select( e => new GroundEdit( e.Key, 0, e.Value ) ).ToArray()
		} );
		course.Resume( Revision, NextId );
		return course;
	}

	/// <summary>What turns one course into another, so a resync edits the live world instead of rebuilding it.</summary>
	public static Change Between( Course from, Course to )
	{
		var vertices = from.Ground.Edits.Keys.Union( to.Ground.Edits.Keys );
		return new Change
		{
			Removed = from.Pieces.Values.Where( p => to.Find( p.Id ) != p ).ToArray(),
			Added = to.Pieces.Values.Where( p => from.Find( p.Id ) != p ).ToArray(),
			Terrain = vertices.Where( v => from.Ground.Edit( v ) != to.Ground.Edit( v ) )
				.Select( v => new GroundEdit( v, from.Ground.Edit( v ), to.Ground.Edit( v ) ) ).ToArray(),
			Hidden = to.HiddenScenery.Except( from.HiddenScenery ).ToArray(),
			Shown = from.HiddenScenery.Except( to.HiddenScenery ).ToArray()
		};
	}
}
