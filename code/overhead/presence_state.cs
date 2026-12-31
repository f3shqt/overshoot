namespace Overshoot;

public readonly record struct OverheadPose( Vector3 Eye, float Yaw, float Pitch );

public readonly record struct BrushRing( Vector3 Centre, float Radius );

public sealed class PresenceState
{
	public const int MaxParts = 64;
	public static readonly PresenceState Nothing = new();

	public OverheadPose? Camera { get; init; }
	public Vector3? LookPoint { get; init; }
	public HandCode Hand { get; init; }
	public PartsPreview Preview { get; init; } = PartsPreview.None;
	public int[] HeldIds { get; init; } = Array.Empty<int>();
	public BrushRing? Brush { get; init; }

	public bool Overhead => Camera != null;

	public string Doing
	{
		get
		{
			if ( Hand.Ground is GroundTool tool ) return Brush == null ? "" : DescribeGroundwork( tool );
			if ( Hand == HandCode.Selecting ) return DescribeMove( Math.Max( Preview.Count, HeldIds.Length ) );
			return Hand.Part is PieceKind kind ? DescribePlacing( kind, Preview.Count ) : "";
		}
	}

	static string DescribeGroundwork( GroundTool tool ) => tool switch
	{
		GroundTool.Raise => "Raising ground",
		GroundTool.Lower => "Lowering ground",
		GroundTool.Flatten => "Flattening ground",
		_ => "Restoring ground"
	};

	static string DescribeMove( int count ) => count switch
	{
		0 => "",
		1 => "Moving a part",
		_ => $"Moving {count} parts"
	};

	static string DescribePlacing( PieceKind kind, int count )
	{
		if ( count == 0 ) return "";
		var name = PieceInfo.Of( kind ).Name.ToLowerInvariant();
		return count == 1 ? $"Placing {name}" : $"Placing {count} × {name}";
	}
}

public sealed record PartsPreview( Piece[] Parts, BBox? BoundsInstead, int Count )
{
	public static readonly PartsPreview None = new( Array.Empty<Piece>(), null, 0 );

	public static PartsPreview Of( IReadOnlyList<Piece> pieces )
	{
		if ( pieces.Count <= PresenceState.MaxParts ) return new( pieces.ToArray(), null, pieces.Count );
		return new( Array.Empty<Piece>(), BoundsOf( pieces ), Math.Min( pieces.Count, Change.MaxPieces ) );
	}

	static BBox BoundsOf( IReadOnlyList<Piece> pieces )
	{
		var whole = Solids.Bounds( pieces[0] );
		foreach ( var piece in pieces )
		{
			var bounds = Solids.Bounds( piece );
			whole = new BBox( Vector3.Min( whole.Mins, bounds.Mins ), Vector3.Max( whole.Maxs, bounds.Maxs ) );
		}
		return whole;
	}
}

public readonly record struct HandCode( byte Value )
{
	const byte FirstPart = 1, FirstGroundTool = 100, SelectTool = 200;

	public static readonly HandCode Empty = default;
	public static readonly HandCode Selecting = new( SelectTool );
	public static HandCode Of( PieceKind kind ) => new( (byte)(FirstPart + (int)kind) );
	public static HandCode Of( GroundTool tool ) => new( (byte)(FirstGroundTool + (int)tool) );

	public PieceKind? Part => Value is >= FirstPart and < FirstGroundTool ? (PieceKind)(Value - FirstPart) : null;
	public GroundTool? Ground => Value is >= FirstGroundTool and < SelectTool ? (GroundTool)(Value - FirstGroundTool) : null;

	public bool IsKnown =>
		this == Empty || this == Selecting || Part is PieceKind kind && PieceInfo.IsKnown( kind ) || Ground <= GroundTool.Restore;
}
