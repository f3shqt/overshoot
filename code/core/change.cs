using System.IO;

namespace Overshoot;

/// <summary>One ground vertex, in <see cref="Ground.Step"/> units relative to the preset.</summary>
public readonly record struct GroundEdit( int Vertex, short Before, short After );

/// <summary>Every edit to a course is one of these: placing, moving, removing, digging, clearing rocks and undo.
/// In a request, new parts have negative IDs and the host numbers them. A moved part appears in Removed and in
/// Added with the same positive ID, so its speaker group survives the move.</summary>
public sealed class Change
{
	public Piece[] Removed { get; init; } = Array.Empty<Piece>();
	public Piece[] Added { get; init; } = Array.Empty<Piece>();
	public GroundEdit[] Terrain { get; init; } = Array.Empty<GroundEdit>();
	/// <summary>Preset scenery indices.</summary>
	public int[] Hidden { get; init; } = Array.Empty<int>();
	public int[] Shown { get; init; } = Array.Empty<int>();
	/// <summary>Player slot that asked for it. Set by the host.</summary>
	public int Author { get; set; } = -1;

	const byte Format = 3;
	public const int MaxPieces = 512, MaxTerrain = 4096, MaxScenery = 512;
	/// <summary>Small enough for one message.</summary>
	public bool Fits => Removed.Length <= MaxPieces && Added.Length <= MaxPieces && Hidden.Length <= MaxScenery && Shown.Length <= MaxScenery;
	public bool Empty => Removed.Length + Added.Length + Terrain.Length + Hidden.Length + Shown.Length == 0;

	public Change Inverse() => new()
	{
		Removed = Added, Added = Removed, Hidden = Shown, Shown = Hidden,
		Terrain = Terrain.Select( t => new GroundEdit( t.Vertex, t.After, t.Before ) ).ToArray()
	};

	/// <summary>The same change in pieces that fit. Whatever is fixed to a part goes before that part does. A move has
	/// to stay whole, because its parts would block each other halfway.</summary>
	public IEnumerable<Change> Batches()
	{
		bool move = Removed.Length > 0 && Added.Length > 0;
		if ( Fits || move ) return new[] { this };
		return Removed.OrderBy( p => p.Mount == 0 ).Chunk( MaxPieces ).Select( some => new Change { Removed = some } )
			.Concat( Added.Chunk( MaxPieces ).Select( some => new Change { Added = some } ) );
	}

	public byte[] Encode()
	{
		using var stream = new MemoryStream();
		using var w = new BinaryWriter( stream );
		w.Write( Format );
		w.Write( (sbyte)Author );
		Write( w, Removed );
		Write( w, Added );
		w.Write( (ushort)Terrain.Length );
		foreach ( var t in Terrain ) { w.Write( t.Vertex ); w.Write( t.Before ); w.Write( t.After ); }
		foreach ( var list in new[] { Hidden, Shown } )
		{
			w.Write( (ushort)list.Length );
			foreach ( int i in list ) w.Write( i );
		}
		w.Flush();
		return stream.ToArray();
	}

	/// <summary>Null for anything malformed. Never throws on hostile input.</summary>
	public static Change Decode( byte[] data )
	{
		if ( data == null || data.Length is < 12 or > 256 * 1024 ) return null;
		try
		{
			using var r = new BinaryReader( new MemoryStream( data ) );
			if ( r.ReadByte() != Format ) return null;
			int author = r.ReadSByte();
			var removed = Read( r );
			var added = Read( r );
			int n = r.ReadUInt16();
			if ( removed == null || added == null || n > MaxTerrain ) return null;
			var terrain = new GroundEdit[n];
			for ( int i = 0; i < n; i++ ) terrain[i] = new( r.ReadInt32(), r.ReadInt16(), r.ReadInt16() );
			var scenery = new int[2][];
			for ( int j = 0; j < 2; j++ )
			{
				n = r.ReadUInt16();
				if ( n > MaxScenery ) return null;
				scenery[j] = new int[n];
				for ( int i = 0; i < n; i++ ) scenery[j][i] = r.ReadInt32();
			}
			return new Change { Removed = removed, Added = added, Terrain = terrain, Hidden = scenery[0], Shown = scenery[1], Author = author };
		}
		catch ( Exception ) { return null; }
	}

	public static void Write( BinaryWriter w, IReadOnlyList<Piece> pieces )
	{
		w.Write( (ushort)pieces.Count );
		foreach ( var p in pieces ) PieceRecord.Write( w, p );
	}

	public static Piece[] Read( BinaryReader r, int limit = MaxPieces )
	{
		int n = r.ReadUInt16();
		if ( n > limit ) return null;
		var pieces = new Piece[n];
		for ( int i = 0; i < n; i++ )
		{
			var piece = pieces[i] = PieceRecord.Read( r );
			var turn = piece.Rotation;
			float length = turn.x * turn.x + turn.y * turn.y + turn.z * turn.z + turn.w * turn.w;
			if ( !PieceInfo.Known( piece.Kind ) || !piece.Info.Accepts( piece.Settings ) || !piece.Finite || MathF.Abs( length - 1 ) > .01f ) return null;
		}
		return pieces;
	}
}
