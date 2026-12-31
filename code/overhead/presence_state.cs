using System.IO;

namespace Overshoot;

/// <summary>What one player shows the others: where they look and what they are about to do.</summary>
public sealed class PresenceState
{
	/// <summary>More parts than this are shown as one box.</summary>
	public const int MaxParts = 64;
	public const int MaxBytes = 2000;
	/// <summary>Values of <see cref="Hand"/>. A part is its kind plus one.</summary>
	public const byte Empty = 0, Brush = 100, Select = 200;
	const byte Version = 2;
	const float Grain = 16, Root = 1.41421356f;

	public bool Overhead { get; init; }
	/// <summary>Camera place and direction. Only sent while overhead.</summary>
	public Vector3 Eye { get; init; }
	public float Yaw { get; init; }
	public float Pitch { get; init; }
	/// <summary>The point of the course they look or point at.</summary>
	public Vector3? Look { get; init; }
	public byte Hand { get; init; }
	/// <summary>The preview, without IDs or mounts, and only the settings that show.</summary>
	public Piece[] Parts { get; init; } = Array.Empty<Piece>();
	/// <summary>Stands in for the preview when it has too many parts.</summary>
	public BBox? Bulk { get; init; }
	public int Count { get; init; }
	/// <summary>Finished parts they have picked up or selected.</summary>
	public int[] Held { get; init; } = Array.Empty<int>();
	public Vector3? Ring { get; init; }
	public float Radius { get; init; }

	public static readonly PresenceState Nothing = new();

	public PieceKind? Kind => Hand is > Empty and < Brush ? (PieceKind)(Hand - 1) : null;

	/// <summary>A few words for the friends list, or empty when there is nothing to tell.</summary>
	public string Doing
	{
		get
		{
			if ( Hand >= Brush && Hand < Select )
				return Ring == null ? "" : (GroundTool)(Hand - Brush) switch
				{
					GroundTool.Raise => "Raising ground", GroundTool.Lower => "Lowering ground",
					GroundTool.Flatten => "Flattening ground", _ => "Restoring ground"
				};
			if ( Hand == Select ) return Held.Length == 0 && Count == 0 ? "" : Math.Max( Count, Held.Length ) is var n && n == 1 ? "Moving a part" : $"Moving {n} parts";
			if ( Kind is not PieceKind kind || Count == 0 ) return "";
			var name = PieceInfo.Of( kind ).Name.ToLowerInvariant();
			return Count == 1 ? $"Placing {name}" : $"Placing {Count} × {name}";
		}
	}

	/// <summary>Fill the preview, or the box that stands in for it.</summary>
	public static (Piece[] Parts, BBox? Bulk, int Count) Pack( IReadOnlyList<Piece> pieces )
	{
		if ( pieces.Count <= MaxParts ) return (pieces.ToArray(), null, pieces.Count);
		var box = Solids.Bounds( pieces[0] );
		foreach ( var p in pieces )
		{
			var b = Solids.Bounds( p );
			box = new BBox( Vector3.Min( box.Mins, b.Mins ), Vector3.Max( box.Maxs, b.Maxs ) );
		}
		return (Array.Empty<Piece>(), box, Math.Min( pieces.Count, Placing.Limit ));
	}

	// ---- bytes

	public byte[] Encode()
	{
		using var stream = new MemoryStream();
		using var w = new BinaryWriter( stream );
		w.Write( Version );
		w.Write( (byte)((Overhead ? 1 : 0) | (Look != null ? 2 : 0) | (Bulk != null ? 4 : 0) | (Ring != null ? 8 : 0)) );
		w.Write( Hand );
		if ( Overhead )
		{
			Put( w, Eye );
			w.Write( (ushort)(int)MathF.Round( (Yaw % 360 + 360) % 360 / 360 * 65536 ) );
			w.Write( (short)MathF.Round( Math.Clamp( Pitch, -90, 90 ) * 300 ) );
		}
		if ( Look is Vector3 look ) Put( w, look );
		if ( Bulk is BBox box )
		{
			Put( w, box.Mins );
			Put( w, box.Maxs );
			w.Write( (ushort)Count );
		}
		if ( Ring is Vector3 ring )
		{
			Put( w, ring );
			w.Write( (ushort)Math.Clamp( Radius, 0, 60000 ) );
		}
		w.Write( (byte)Math.Min( Parts.Length, MaxParts ) );
		foreach ( var p in Parts.Take( MaxParts ) ) Put( w, p );
		PutSettings( w, Parts.Take( MaxParts ).Select( p => p.Settings.Shape ).ToArray() );
		w.Write( (byte)Math.Min( Held.Length, MaxParts ) );
		foreach ( int id in Held.Take( MaxParts ) ) w.Write7BitEncodedInt( id );
		w.Flush();
		return stream.ToArray();
	}

	/// <summary>Null for anything malformed. Never throws.</summary>
	public static PresenceState Decode( ReadOnlySpan<byte> data )
	{
		if ( data.Length is < 5 or > MaxBytes ) return null;
		try
		{
			using var stream = new MemoryStream( data.ToArray() );
			using var r = new BinaryReader( stream );
			if ( r.ReadByte() != Version ) return null;
			int flags = r.ReadByte();
			byte hand = r.ReadByte();
			if ( flags > 15 || !Known( hand ) ) return null;
			Vector3 eye = default;
			float yaw = 0, pitch = 0;
			if ( (flags & 1) != 0 )
			{
				eye = Take( r );
				yaw = r.ReadUInt16() * 360f / 65536;
				pitch = r.ReadInt16() / 300f;
				if ( MathF.Abs( pitch ) > 90 ) return null;
			}
			Vector3? look = (flags & 2) != 0 ? Take( r ) : null;
			BBox? bulk = null;
			int count = 0;
			if ( (flags & 4) != 0 )
			{
				var low = Take( r );
				var high = Take( r );
				count = r.ReadUInt16();
				if ( low.x > high.x || low.y > high.y || low.z > high.z || count is <= MaxParts or > Placing.Limit ) return null;
				bulk = new BBox( low, high );
			}
			Vector3? ring = null;
			float radius = 0;
			if ( (flags & 8) != 0 )
			{
				ring = Take( r );
				radius = r.ReadUInt16();
				if ( radius > 2000 ) return null;
			}
			int n = r.ReadByte();
			if ( n > MaxParts || bulk != null && n > 0 ) return null;
			var parts = new Piece[n];
			for ( int i = 0; i < n; i++ )
			{
				if ( TakePiece( r ) is not Piece p ) return null;
				parts[i] = p;
			}
			if ( !TakeSettings( r, parts ) ) return null;
			if ( bulk == null ) count = n;
			n = r.ReadByte();
			if ( n > MaxParts ) return null;
			var held = new int[n];
			for ( int i = 0; i < n; i++ )
				if ( (held[i] = r.Read7BitEncodedInt()) <= 0 ) return null;
			if ( stream.Position != stream.Length ) return null;
			return new() { Overhead = (flags & 1) != 0, Eye = eye, Yaw = yaw, Pitch = pitch, Look = look, Hand = hand, Parts = parts, Bulk = bulk, Count = count, Held = held, Ring = ring, Radius = radius };
		}
		catch ( Exception ) { return null; }
	}

	static bool Known( byte hand ) => hand is Empty or Select || hand < Brush && PieceInfo.Known( (PieceKind)(hand - 1) ) || hand >= Brush && hand - Brush <= (int)GroundTool.Restore;

	/// <summary>Neighbours in a preview mostly share their settings, so each run is written once.</summary>
	static void PutSettings( BinaryWriter w, PieceSettings[] settings )
	{
		for ( int start = 0, end; start < settings.Length; start = end )
		{
			end = start + 1;
			while ( end < settings.Length && settings[end] == settings[start] ) end++;
			w.Write( (byte)(end - start) );
			w.Write7BitEncodedInt64( (long)settings[start].Packed );
		}
	}

	static bool TakeSettings( BinaryReader r, Piece[] parts )
	{
		for ( int i = 0; i < parts.Length; )
		{
			int run = r.ReadByte();
			var settings = new PieceSettings( (ulong)r.Read7BitEncodedInt64() );
			if ( run == 0 || run > parts.Length - i ) return false;
			for ( int end = i + run; i < end; i++ )
			{
				if ( !parts[i].Info.Accepts( settings ) ) return false;
				parts[i] = parts[i] with { Settings = settings };
			}
		}
		return true;
	}

	/// <summary>Three bytes an axis, in sixteenths of a unit.</summary>
	static void Put( BinaryWriter w, Vector3 p )
	{
		for ( int i = 0; i < 3; i++ )
		{
			int v = float.IsFinite( p[i] ) ? (int)MathF.Round( Math.Clamp( p[i], -500000, 500000 ) * Grain ) : 0;
			w.Write( (short)v );
			w.Write( (sbyte)(v >> 16) );
		}
	}

	static Vector3 Take( BinaryReader r )
	{
		float One() { int low = r.ReadUInt16(); return ((r.ReadSByte() << 16) | low) / Grain; }
		return new Vector3( One(), One(), One() );
	}

	/// <summary>Parts on the grid need no rotation bytes, only their quarter.</summary>
	static void Put( BinaryWriter w, Piece p )
	{
		int quarter = Placing.QuarterOf( p.Rotation );
		if ( quarter >= 0 )
		{
			w.Write( (byte)((int)p.Kind | quarter << 5) );
			Put( w, p.Position );
			return;
		}
		// The largest of the four numbers follows from the other three.
		var q = new[] { p.Rotation.x, p.Rotation.y, p.Rotation.z, p.Rotation.w };
		int top = 0;
		for ( int i = 1; i < 4; i++ ) if ( MathF.Abs( q[i] ) > MathF.Abs( q[top] ) ) top = i;
		float sign = q[top] < 0 ? -1 : 1;
		w.Write( (byte)((int)p.Kind | top << 5 | 128) );
		Put( w, p.Position );
		for ( int i = 0; i < 4; i++ ) if ( i != top ) w.Write( (short)MathF.Round( Math.Clamp( q[i] * sign * Root, -1, 1 ) * 32767 ) );
	}

	static Piece? TakePiece( BinaryReader r )
	{
		byte head = r.ReadByte();
		var kind = (PieceKind)(head & 31);
		int top = head >> 5 & 3;
		if ( !PieceInfo.Known( kind ) ) return null;
		var at = Take( r );
		if ( head < 128 ) return new Piece( 0, kind, at, Placing.Quarter( top ) );
		var q = new float[4];
		float rest = 1;
		for ( int i = 0; i < 4; i++ )
		{
			if ( i == top ) continue;
			q[i] = r.ReadInt16() / 32767f / Root;
			rest -= q[i] * q[i];
		}
		if ( rest < .2f ) return null;
		q[top] = MathF.Sqrt( rest );
		return new Piece( 0, kind, at, new Rotation( q[0], q[1], q[2], q[3] ) );
	}
}

public enum PresenceSend { None, Motion, Final }

/// <summary>Decides when to share. Motion goes out at most twelve times a second and may be lost. Once things have
/// been still for a moment the last state is sent again so that it surely arrives. Then nothing.</summary>
public sealed class PresencePace
{
	public const double Beat = 1 / 12.0, Rest = .3;
	byte[] sent = PresenceState.Nothing.Encode();
	double last = double.MinValue;
	bool settled = true;

	/// <summary>Somebody new is here who has seen nothing yet.</summary>
	public void Again() => settled = false;

	public PresenceSend Next( byte[] state, double now )
	{
		bool same = state.AsSpan().SequenceEqual( sent );
		if ( same && settled || now - last < (same ? Rest : Beat) ) return PresenceSend.None;
		last = now;
		sent = state;
		settled = same;
		return same ? PresenceSend.Final : PresenceSend.Motion;
	}

	/// <summary>Sequence numbers go round. Late motion must not undo what came after it.</summary>
	public static bool Newer( ushort next, ushort than ) => (short)(ushort)(next - than) > 0;
}
