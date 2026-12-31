namespace Overshoot;

public sealed class Footing
{
	const float FallDepthUnderSea = 40, FallLineMargin = 20;
	const float MaxToeDepth = 4, GroundThickness = 400;
	const float SurfaceClearance = .1f, PadClearance = 10;

	static readonly float[] SearchHeights = { 2, 14, 40, 80, 140, 240 };
	static readonly float[] SearchRadii = { 40, 80, 140, 220, 320 };

	readonly GameObject rider;
	readonly Course course;

	public Footing( GameObject rider, Course course )
	{
		this.rider = rider;
		this.course = course;
	}

	public bool IsBelowFallLine( Vector3 feet ) => IsBelowFallLine( feet, 0 );

	bool IsBelowFallLine( Vector3 feet, float margin ) =>
		feet.z < course.Preset.KillZ + margin
		|| course.Preset.Water is float seaLevel && feet.z < seaLevel - FallDepthUnderSea + margin;

	public bool IsSunkIntoGround( Vector3 feet, float minDepth ) =>
		course.Ground.IsSolid( feet ) && feet.z < course.Ground.HeightAt( feet ) - minDepth;

	public bool IsNearPad( Vector3 feet )
	{
		var box = StandingRoom.RoomyBody.Translate( feet );
		var surroundings = new BBox( box.Mins - PadClearance, box.Maxs + PadClearance );
		return course.Near( surroundings ).Any( piece => piece.Info.IsPad );
	}

	public Vector3? FindRoomBelow( Vector3 point, float searchUp, float searchDown ) =>
		FindFitBelow( StandingRoom.RoomyBody, point, searchUp, searchDown );

	public Vector3? FindNear( Vector3 point ) => FindAt( point ) ?? FindAround( point );

	public Vector3 FindNearOrOnTop( Vector3 point ) => FindNear( point ) ?? StandingRoom.OnTopOfEverything( course, point );

	Vector3? FindAt( Vector3 point )
	{
		foreach ( float height in SearchHeights )
			if ( FindFitBelow( StandingRoom.Body, point, height, 24 ) is Vector3 feet ) return feet;
		return FindRoomBelow( point, 2, 200 );
	}

	Vector3? FindAround( Vector3 point )
	{
		foreach ( var beside in StandingRoom.Around( point, SearchRadii ) )
			foreach ( float height in SearchHeights )
				if ( FindRoomBelow( beside, height, 120 ) is Vector3 feet && !IsNearPad( feet ) ) return feet;
		return null;
	}

	Vector3? FindFitBelow( BBox body, Vector3 point, float searchUp, float searchDown )
	{
		var hit = rider.TraceAround( body, point + Vector3.Up * searchUp, point - Vector3.Up * searchDown ).Run();
		if ( hit.StartedSolid || !hit.Hit || !MovementRules.IsWalkable( hit.Normal ) ) return null;
		var feet = hit.EndPosition + Vector3.Up * SurfaceClearance;
		return IsOpenInRecords( feet, body ) ? feet : null;
	}

	// Colliders for a new part can arrive a moment after its record, so a clear trace is not enough.
	bool IsOpenInRecords( Vector3 feet, BBox body ) =>
		!IsBelowFallLine( feet, FallLineMargin ) && !IsBuriedInGround( feet ) && !course.HasSolidPieceIn( body.Translate( feet ) );

	bool IsBuriedInGround( Vector3 feet ) =>
		IsSunkIntoGround( feet, MaxToeDepth ) && !IsSunkIntoGround( feet, GroundThickness );
}
