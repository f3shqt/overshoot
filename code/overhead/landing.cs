namespace Overshoot;

public static class Landing
{
	const float RiseStep = 8, MaxRiseAtPoint = 160, MaxRiseBeside = 24;
	const float FloorSearchUp = 120, FloorSearchLength = 320, MinLevelNormalZ = .75f;
	const float FootHalfWidth = 12, MaxToeDepth = 4;
	static readonly float[] SearchRadii = { 40, 80, 140 };

	public static Vector3? Find( Course course, Vector3 point, Func<Vector3, bool> isFreeInScene )
	{
		if ( RiseUntilFree( course, point, MaxRiseAtPoint, isFreeInScene ) is Vector3 here ) return here;
		foreach ( var beside in StandingRoom.Around( point, SearchRadii ) )
		{
			var floor = Aiming.Cast( course, beside + Vector3.Up * FloorSearchUp, Vector3.Down, FloorSearchLength, piece => piece.Info.IsStructure );
			bool level = floor.Hit && floor.Normal.z > MinLevelNormalZ;
			if ( level && RiseUntilFree( course, floor.Point, MaxRiseBeside, isFreeInScene ) is Vector3 feet ) return feet;
		}
		return null;
	}

	static Vector3? RiseUntilFree( Course course, Vector3 point, float maxRise, Func<Vector3, bool> isFreeInScene )
	{
		for ( float rise = 1; rise <= maxRise; rise += RiseStep )
		{
			var feet = point + Vector3.Up * rise;
			if ( IsOpen( course, feet ) && isFreeInScene( feet ) ) return feet;
		}
		return null;
	}

	static bool IsOpen( Course course, Vector3 feet ) =>
		feet.IsFinite && IsInsideWorld( course, feet ) && !HasGroundOverToes( course, feet )
		&& !course.HasSolidPieceIn( StandingRoom.RoomyBody.Translate( feet ) );

	static bool IsInsideWorld( Course course, Vector3 feet )
	{
		var preset = course.Preset;
		float lowest = preset.Water ?? preset.KillZ + WorldPreset.KillZClearance;
		return feet.z >= lowest && feet.z <= preset.Ceiling
			&& course.Ground.HasVertex( course.Ground.CellAt( feet.x ), course.Ground.CellAt( feet.y ) );
	}

	static bool HasGroundOverToes( Course course, Vector3 feet )
	{
		foreach ( float x in new[] { FootHalfWidth, -FootHalfWidth } )
			foreach ( float y in new[] { FootHalfWidth, -FootHalfWidth } )
			{
				var corner = feet + new Vector3( x, y, 0 );
				if ( course.Ground.IsSolid( corner ) && course.Ground.HeightAt( corner ) > feet.z + MaxToeDepth ) return true;
			}
		return false;
	}
}
