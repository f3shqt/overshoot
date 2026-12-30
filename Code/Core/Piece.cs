namespace Overshoot;

public enum PieceKind : byte
{
	Block, HalfBlock, Wedge, LongRamp, Deck, SmallBank, SurfBank, BankedTurn,
	BoostStrip, JumpPad, LaunchPad, Rebound, Boombox, Buggy
}

public enum PieceGroup { Structure, Movement, Extras }

/// <summary>One placed part. The origin is the centre of the base (or of the contact face for a mounted
/// part). +X is forward and uphill, +Z is out of the surface. Mount is the part it is fixed to, 0 for ground.
/// This record is the whole saved and networked state of a part.</summary>
public readonly record struct Piece( int Id, PieceKind Kind, Vector3 Position, Rotation Rotation, int Mount = 0 )
{
	public PieceInfo Info => PieceInfo.Of( Kind );
	public Transform Pose => new( Position, Rotation );
	public bool Finite => Position.IsFinite && float.IsFinite( Rotation.x + Rotation.y + Rotation.z + Rotation.w );
}

/// <summary>Catalogue entry. Hulls are convex, in local space, and are used for collision, overlap and previews.</summary>
public sealed class PieceInfo
{
	public PieceKind Kind { get; init; }
	public string Name { get; init; }
	public string Icon { get; init; }
	public PieceGroup Group { get; init; }
	/// <summary>Bounds in inches. The base is at Z 0 and X/Y are centred.</summary>
	public Vector3 Size { get; init; }
	/// <summary>Mounts to any face, at any angle. Never blocks movement. Triggers on contact.</summary>
	public bool Pad { get; init; }
	/// <summary>Stands on a surface (boombox, buggy) instead of snapping to the building grid.</summary>
	public bool Prop { get; init; }
	public bool Structure => !Pad && !Prop;
	/// <summary>Rises along +X. Zero for level parts.</summary>
	public float Rise { get; init; }
	public Vector3[][] Hulls { get; init; }

	public static IReadOnlyList<PieceInfo> All { get; } = Catalogue();
	public static PieceInfo Of( PieceKind kind ) => All[(int)kind];
	public static bool Known( PieceKind kind ) => (int)kind < All.Count;

	static PieceInfo[] Catalogue() => new[]
	{
		Solid( PieceKind.Block, "Block", "block", 50, 50, 50 ),
		Solid( PieceKind.HalfBlock, "Half block", "half_block", 50, 50, 25 ),
		Ramp( PieceKind.Wedge, "Wedge", "wedge", 50, 50, 25 ),
		Ramp( PieceKind.LongRamp, "Long ramp", "long_ramp", 150, 100, 75 ),
		Solid( PieceKind.Deck, "Deck", "deck", 200, 200, 25 ),
		Ramp( PieceKind.SmallBank, "Small bank", "small_bank", 100, 200, 125 ),
		Ramp( PieceKind.SurfBank, "Surf bank", "surf_bank", 200, 400, 250 ),
		new() { Kind = PieceKind.BankedTurn, Name = "Banked turn", Icon = "banked_turn", Group = PieceGroup.Structure,
			Size = new( 400, 400, BankedTurn.Height ), Hulls = BankedTurn.Hulls() },
		Plate( PieceKind.BoostStrip, "Boost strip", "boost_strip", 100, 60 ),
		Plate( PieceKind.JumpPad, "Jump pad", "jump_pad", 60, 60 ),
		Plate( PieceKind.LaunchPad, "Launch pad", "launch_pad", 60, 60 ),
		Plate( PieceKind.Rebound, "Rebound plate", "rebound", 100, 100 ),
		Prop_( PieceKind.Boombox, "Boombox", "boombox", 16, 30, 19 ),
		Prop_( PieceKind.Buggy, "Buggy", "buggy", 80, 50, 72 )
	};

	static PieceInfo Solid( PieceKind kind, string name, string icon, float x, float y, float z ) => new()
	{
		Kind = kind, Name = name, Icon = icon, Group = PieceGroup.Structure, Size = new( x, y, z ), Hulls = new[] { Box( x, y, z ) }
	};

	static PieceInfo Ramp( PieceKind kind, string name, string icon, float x, float y, float z )
	{
		float a = x / 2, b = y / 2;
		return new()
		{
			Kind = kind, Name = name, Icon = icon, Group = PieceGroup.Structure, Size = new( x, y, z ), Rise = z,
			Hulls = new[] { new Vector3[] { new( -a, -b, 0 ), new( a, -b, 0 ), new( a, b, 0 ), new( -a, b, 0 ), new( a, -b, z ), new( a, b, z ) } }
		};
	}

	static PieceInfo Plate( PieceKind kind, string name, string icon, float x, float y ) => new()
	{
		Kind = kind, Name = name, Icon = icon, Group = PieceGroup.Movement, Pad = true, Size = new( x, y, 4 ), Hulls = new[] { Box( x, y, 4 ) }
	};

	static PieceInfo Prop_( PieceKind kind, string name, string icon, float x, float y, float z ) => new()
	{
		Kind = kind, Name = name, Icon = icon, Group = PieceGroup.Extras, Prop = true, Size = new( x, y, z ), Hulls = new[] { Box( x, y, z ) }
	};

	static Vector3[] Box( float x, float y, float z )
	{
		x /= 2;
		y /= 2;
		return new Vector3[] { new( -x, -y, 0 ), new( x, -y, 0 ), new( x, y, 0 ), new( -x, y, 0 ), new( -x, -y, z ), new( x, -y, z ), new( x, y, z ), new( -x, y, z ) };
	}
}

/// <summary>A left-hand quarter turn. Enter along +X at the -X edge, leave along +Y at the +Y edge.
/// Both ends start level with the floor and the outside wall rises between them.</summary>
public static class BankedTurn
{
	public const float Inner = 100, Outer = 400, Height = 120;
	public const int Arc = 12, Across = 4;

	/// <summary>Point on the running surface. Both arguments run 0..1: along the arc, then inside to outside.</summary>
	public static Vector3 Point( float along, float across )
	{
		float angle = along * MathF.PI / 2;
		float r = Inner + (Outer - Inner) * across;
		float ease = Math.Clamp( MathF.Min( along, 1 - along ) * 2, 0, 1 );
		ease = ease * ease * (3 - 2 * ease);
		return new( -200 + r * MathF.Sin( angle ), 200 - r * MathF.Cos( angle ), Height * ease * MathF.Pow( across, 1.6f ) );
	}

	/// <summary>Top faces, anticlockwise from above.</summary>
	public static IEnumerable<(Vector3 A, Vector3 B, Vector3 C)> Faces()
	{
		for ( int i = 0; i < Arc; i++ )
			for ( int j = 0; j < Across; j++ )
			{
				Vector3 P( int x, int y ) => Point( (i + x) / (float)Arc, (j + y) / (float)Across );
				var a = P( 0, 0 );
				var b = P( 0, 1 );
				var c = P( 1, 1 );
				var d = P( 1, 0 );
				yield return (a, b, c);
				yield return (a, c, d);
			}
	}

	internal static Vector3[][] Hulls()
	{
		var hulls = new List<Vector3[]>();
		foreach ( var (a, b, c) in Faces() )
		{
			// The flat corners need a sliver of depth, or a raised turn has a hole there. It stays inside the overlap skin.
			float under = MathF.Max( a.z, MathF.Max( b.z, c.z ) ) < .5f ? -.5f : 0;
			hulls.Add( new[] { a, b, c, a.WithZ( under ), b.WithZ( under ), c.WithZ( under ) }.Distinct().ToArray() );
		}
		return hulls.ToArray();
	}
}
