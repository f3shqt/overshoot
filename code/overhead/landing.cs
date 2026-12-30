namespace Overshoot;

/// <summary>Finds where a rider can stand at or beside a chosen point. No scene access: the caller adds its own test for rocks and people.</summary>
public static class Landing
{
	static readonly BBox Body = new( new Vector3( -16, -16, 0 ), new Vector3( 16, 16, 72 ) );
	static readonly float[] Rings = { 40, 80, 140 };

	/// <summary>Feet position, or null. The point itself may be steep, so a surf wall can be tried from its face. The spots around it are level.</summary>
	public static Vector3? Find( Course course, Vector3 at, Func<Vector3, bool> free = null )
	{
		if ( Rise( course, at, 160, free ) is Vector3 here ) return here;
		foreach ( float ring in Rings )
			for ( int i = 0; i < 8; i++ )
			{
				var from = at + Rotation.FromYaw( i * 45 ).Forward * ring + Vector3.Up * 120;
				var floor = Aiming.Cast( course, from, Vector3.Down, 320, p => p.Info.Structure );
				if ( floor.Hit && floor.Normal.z > .75f && Rise( course, floor.Point, 24, free ) is Vector3 spot ) return spot;
			}
		return null;
	}

	/// <summary>Lift the feet until the body is clear of whatever the point lies on.</summary>
	static Vector3? Rise( Course course, Vector3 at, float limit, Func<Vector3, bool> free )
	{
		for ( float up = 1; up <= limit; up += 8 )
		{
			var feet = at + Vector3.Up * up;
			if ( Open( course, feet ) && (free == null || free( feet )) ) return feet;
		}
		return null;
	}

	public static bool Open( Course course, Vector3 feet )
	{
		var preset = course.Preset;
		if ( !feet.IsFinite || feet.z > preset.Ceiling || feet.z < (preset.Water ?? preset.KillZ + 100) || !course.Ground.Inside( Cell( course, feet.x ), Cell( course, feet.y ) ) ) return false;
		for ( int i = 0; i < 4; i++ )
		{
			var corner = feet + new Vector3( i < 2 ? 12 : -12, i % 2 == 0 ? 12 : -12, 0 );
			if ( course.Ground.Solid( corner ) && course.Ground.HeightAt( corner ) > feet.z + 4 ) return false;
		}
		var box = Body.Translate( feet );
		foreach ( var p in course.Near( box ) )
			if ( p.Info.Blocks && Solids.Overlap( p, box ) ) return false;
		return true;
	}

	static int Cell( Course course, float v ) => (int)MathF.Floor( (v + course.Ground.Extent) / Ground.Cell );
}
