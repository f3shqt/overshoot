namespace Overshoot;

public static class SpawnSearch
{
	const float GroundClearance = 1;
	static readonly float[] SearchRadii = { 60, 120, 180, 240, 300, 360, 420, 480, 540, 600 };

	public static Vector3 Find( Course course, int slot, Func<Vector3, bool> isFreeInScene )
	{
		bool IsFree( Vector3 feet ) =>
			!course.HasSolidPieceIn( StandingRoom.RoomyBody.Translate( feet ) ) && isFreeInScene( feet );

		var start = course.Preset.SpawnFor( slot );
		if ( course.Ground.IsSolid( start ) ) start.z = MathF.Max( start.z, OnGround( course, start ).z );
		if ( IsFree( start ) ) return start;
		foreach ( var beside in StandingRoom.Around( start, SearchRadii ) )
		{
			if ( !course.Ground.IsSolid( beside ) ) continue;
			var feet = OnGround( course, beside );
			if ( IsFree( feet ) ) return feet;
		}
		return StandingRoom.OnTopOfEverything( course, start );
	}

	static Vector3 OnGround( Course course, Vector3 point ) => point.WithZ( course.Ground.HeightAt( point ) + GroundClearance );
}
