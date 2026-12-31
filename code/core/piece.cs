namespace Overshoot;

public enum PieceKind : byte
{
	Block, HalfBlock, Wedge, LongRamp, Deck, SmallBank, SurfBank, BankedTurn,
	BoostStrip, JumpPad, LaunchPad, Rebound, Boombox
}

public enum PieceGroup { Structure, Movement, Extras }

/// <summary>The origin is the centre of the base, or of the contact face for a mounted part.
/// +X is forward and uphill, +Z is out of the surface.</summary>
public readonly record struct Piece( int Id, PieceKind Kind, Vector3 Position, Rotation Rotation, int Mount = 0 )
{
	const float UnitRotationTolerance = .01f;

	public PieceInfo Info => PieceInfo.Of( Kind );
	public Transform Pose => new( Position, Rotation );
	public bool IsFinite => Position.IsFinite && float.IsFinite( Rotation.x + Rotation.y + Rotation.z + Rotation.w );
	internal bool IsMounted => Mount != 0;

	internal bool HasUnitRotation =>
		MathF.Abs( Rotation.x * Rotation.x + Rotation.y * Rotation.y + Rotation.z * Rotation.z + Rotation.w * Rotation.w - 1 ) <= UnitRotationTolerance;
}

public sealed class PieceInfo
{
	const float PadThickness = 4;

	public PieceKind Kind { get; init; }
	public string Name { get; init; }
	public string Icon { get; init; }
	public PieceGroup Group { get; init; }
	public Vector3 Size { get; init; }
	public bool IsPad { get; init; }
	public bool IsProp { get; init; }
	public bool IsStructure => !IsPad && !IsProp;
	public bool CanDragLine { get; init; } = true;
	public bool HasFlatFaces { get; init; } = true;
	public float Rise { get; init; }
	/// <summary>Null for a part whose model is built from its shape.</summary>
	public string ModelPath { get; init; }
	public float ModelYaw { get; init; }
	public float PlacementYaw { get; init; }
	/// <summary>Each hull must be convex.</summary>
	public Vector3[][] Hulls { get; init; }

	public static IReadOnlyList<PieceInfo> All { get; } = CatalogueInKindOrder();
	public static PieceInfo Of( PieceKind kind ) => All[(int)kind];
	public static bool IsKnown( PieceKind kind ) => (int)kind < All.Count;

	static PieceInfo[] CatalogueInKindOrder() => new[]
	{
		BoxPiece( PieceKind.Block, "Block", "block", 50, 50, 50 ),
		BoxPiece( PieceKind.HalfBlock, "Half block", "half_block", 50, 50, 25 ),
		RampPiece( PieceKind.Wedge, "Wedge", "wedge", 50, 50, 25 ),
		RampPiece( PieceKind.LongRamp, "Long ramp", "long_ramp", 150, 100, 75 ),
		BoxPiece( PieceKind.Deck, "Deck", "deck", 200, 200, 25 ),
		RampPiece( PieceKind.SmallBank, "Small bank", "small_bank", 100, 200, 125 ),
		RampPiece( PieceKind.SurfBank, "Surf bank", "surf_bank", 200, 400, 250 ),
		BankedTurnPiece( PieceKind.BankedTurn, "Banked turn", "banked_turn" ),
		PadPiece( PieceKind.BoostStrip, "Boost strip", "boost_strip", 100, 60 ),
		PadPiece( PieceKind.JumpPad, "Jump pad", "jump_pad", 60, 60 ),
		PadPiece( PieceKind.LaunchPad, "Launch pad", "launch_pad", 60, 60 ),
		PadPiece( PieceKind.Rebound, "Rebound plate", "rebound", 100, 100 ),
		// The boombox was modelled facing right. Its speakers belong on +X like everything else in the kit.
		PropPiece( PieceKind.Boombox, "Boombox", "boombox", 16, 30, 19, "models/factory/boombox.vmdl", modelYaw: 90, placementYaw: 180 )
	};

	static PieceInfo BoxPiece( PieceKind kind, string name, string icon, float length, float width, float height ) => new()
	{
		Kind = kind, Name = name, Icon = icon, Group = PieceGroup.Structure,
		Size = new( length, width, height ), Hulls = new[] { BoxHull( length, width, height ) }
	};

	static PieceInfo RampPiece( PieceKind kind, string name, string icon, float length, float width, float height ) => new()
	{
		Kind = kind, Name = name, Icon = icon, Group = PieceGroup.Structure,
		Size = new( length, width, height ), Rise = height, Hulls = new[] { RampHull( length, width, height ) }
	};

	static PieceInfo BankedTurnPiece( PieceKind kind, string name, string icon ) => new()
	{
		Kind = kind, Name = name, Icon = icon, Group = PieceGroup.Structure,
		Size = new( BankedTurn.Outer, BankedTurn.Outer, BankedTurn.Height ), Hulls = BankedTurn.Hulls(),
		CanDragLine = false, HasFlatFaces = false
	};

	static PieceInfo PadPiece( PieceKind kind, string name, string icon, float length, float width ) => new()
	{
		Kind = kind, Name = name, Icon = icon, Group = PieceGroup.Movement, IsPad = true,
		Size = new( length, width, PadThickness ), Hulls = new[] { BoxHull( length, width, PadThickness ) }
	};

	static PieceInfo PropPiece( PieceKind kind, string name, string icon, float length, float width, float height, string modelPath, float modelYaw, float placementYaw ) => new()
	{
		Kind = kind, Name = name, Icon = icon, Group = PieceGroup.Extras, IsProp = true, CanDragLine = false,
		ModelPath = modelPath, ModelYaw = modelYaw, PlacementYaw = placementYaw,
		Size = new( length, width, height ), Hulls = new[] { BoxHull( length, width, height ) }
	};

	static Vector3[] BoxHull( float length, float width, float height )
	{
		float x = length / 2, y = width / 2;
		return new Vector3[]
		{
			new( -x, -y, 0 ), new( x, -y, 0 ), new( x, y, 0 ), new( -x, y, 0 ),
			new( -x, -y, height ), new( x, -y, height ), new( x, y, height ), new( -x, y, height )
		};
	}

	static Vector3[] RampHull( float length, float width, float height )
	{
		float x = length / 2, y = width / 2;
		return new Vector3[]
		{
			new( -x, -y, 0 ), new( x, -y, 0 ), new( x, y, 0 ), new( -x, y, 0 ),
			new( x, -y, height ), new( x, y, height )
		};
	}
}
