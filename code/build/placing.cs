namespace Overshoot;

public readonly record struct Hand( PieceKind Kind, int Facing = 0, int QuarterTurns = 0, int FineTurns = 0 );

public readonly record struct Spot( Piece Piece, string Problem = null )
{
	public Change Change => Placing.Request( new[] { Piece } );
}

/// <summary>Snapping on the building grid. Records in, records out. A quarter is 0 to 3, anticlockwise from +X.</summary>
public static class Placing
{
	public const float Grid = 50, Layer = 25, FineTurnDegrees = 15;

	const float HalfSqrt2 = .70710678f, AlignedCosine = .9999f;
	const float MinPropNormalZ = .9f, MinPadSupportAlignment = .97f, MinPropSupportAlignment = .9f;
	const float SupportSearchHeight = 8, MaxSupportGap = 2;

	// Written out rather than computed, so that rebuilt parts land on exactly the same numbers.
	static readonly Rotation[] quarterRotations =
	{
		Rotation.Identity, new( 0, 0, HalfSqrt2, HalfSqrt2 ), new( 0, 0, 1, 0 ), new( 0, 0, HalfSqrt2, -HalfSqrt2 )
	};

	public static int WrapQuarter( int quarter ) => (quarter % 4 + 4) % 4;
	public static bool IsSideways( int quarter ) => quarter % 2 != 0;
	public static Rotation QuarterRotation( int quarter ) => quarterRotations[WrapQuarter( quarter )];
	public static Vector3 QuarterDirection( int quarter ) => TurnByQuarters( Vector3.Forward, quarter );

	public static Vector3 TurnByQuarters( Vector3 vector, int quarters ) => WrapQuarter( quarters ) switch
	{
		1 => new( -vector.y, vector.x, vector.z ),
		2 => new( -vector.x, -vector.y, vector.z ),
		3 => new( vector.y, -vector.x, vector.z ),
		_ => vector
	};

	/// <summary>-1 for anything but an upright quarter turn.</summary>
	public static int QuarterOf( Rotation rotation )
	{
		if ( rotation.Up.z < AlignedCosine ) return -1;
		var forward = rotation.Forward;
		for ( int quarter = 0; quarter < 4; quarter++ )
			if ( Vector3.Dot( forward, QuarterDirection( quarter ) ) > AlignedCosine ) return quarter;
		return -1;
	}

	public static int NearestQuarter( Vector3 direction ) => WrapQuarter( (int)MathF.Round( MathF.Atan2( direction.y, direction.x ) / (MathF.PI / 2) ) );

	public static float SnapCentre( float centre, float size, float gridOffset = 0 ) =>
		MathF.Round( (centre - size / 2 - gridOffset) / Grid ) * Grid + gridOffset + size / 2;

	public static float SnapToLayer( float value ) => MathF.Round( value / Layer ) * Layer;

	public static Vector2 Footprint( PieceInfo info, int quarter ) =>
		IsSideways( quarter ) ? new( info.Size.y, info.Size.x ) : new( info.Size.x, info.Size.y );

	public static int RequestId( int index ) => -1 - index;
	public static Change Request( IEnumerable<Piece> pieces ) => new() { Added = pieces.Select( ( piece, i ) => piece with { Id = RequestId( i ) } ).ToArray() };

	public static Spot At( Course course, Aim aim, Hand hand, IReadOnlySet<int> ignoredIds = null )
	{
		var info = PieceInfo.Of( hand.Kind );
		if ( info.IsStructure ) return new( StructureSnapping.Snap( course, aim, hand, ignoredIds ) );
		return info.IsPad ? PadSnapping.Snap( course, aim, hand, ignoredIds ) : StandProp( aim, hand );
	}

	public static Func<Piece, bool> AimFilter( PieceKind inHand, IReadOnlySet<int> ignoredIds = null ) => piece =>
		(piece.Info.IsStructure || inHand == PieceKind.BoostStrip && piece.Kind == inHand) && !ignoredIds.Ignores( piece );

	public static int? FindSupport( Course course, Piece piece, IReadOnlySet<int> ignoredIds )
	{
		var up = piece.Rotation.Up;
		var aim = Aiming.Cast( course, piece.Position + up * SupportSearchHeight, -up, SupportSearchHeight * 2, other => other.Info.IsStructure && !ignoredIds.Ignores( other ) );
		float minAlignment = piece.Info.IsPad ? MinPadSupportAlignment : MinPropSupportAlignment;
		bool supported = aim.Hit && MathF.Abs( aim.Distance - SupportSearchHeight ) <= MaxSupportGap && Vector3.Dot( aim.Normal, up ) >= minAlignment;
		return supported ? aim.PieceId : null;
	}

	public static float PropYawOffset( PieceKind kind ) => kind == PieceKind.Boombox ? 180 : 0;

	static Spot StandProp( Aim aim, Hand hand )
	{
		float yaw = hand.Facing * 90 + PropYawOffset( hand.Kind ) + hand.FineTurns * FineTurnDegrees;
		var prop = new Piece( RequestId( 0 ), hand.Kind, aim.Point, Rotation.FromYaw( yaw ).Normal, aim.PieceId );
		return new( prop, aim.Normal.z < MinPropNormalZ ? "Needs a level spot" : null );
	}

	internal static bool Ignores( this IReadOnlySet<int> ignoredIds, Piece piece ) => ignoredIds?.Contains( piece.Id ) == true;

	internal static Piece? FindSameKindAt( Course course, Piece piece, float searchRadius, float maxDistance, Func<Piece, bool> filter )
	{
		Piece? found = null;
		foreach ( var other in course.Near( piece.Position, searchRadius ) )
			if ( other.Kind == piece.Kind && (other.Position - piece.Position).Length < maxDistance && filter( other ) ) found = other;
		return found;
	}
}
