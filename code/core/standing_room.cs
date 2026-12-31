namespace Overshoot;

public static class StandingRoom
{
	const float BodyHeight = 72, BodyHalfWidth = 8, RoomyHalfWidth = 16;
	const float SlopeAllowance = 21;
	const float OnTopClearance = 2;
	const float ColumnHalfHeight = 20000;
	const int SearchDirections = 8;

	public static readonly BBox Body = UprightBox( BodyHalfWidth, 0, BodyHeight );
	public static readonly BBox RoomyBody = UprightBox( RoomyHalfWidth, 0, BodyHeight );
	static readonly BBox BodyAboveSlopes = UprightBox( RoomyHalfWidth - 1, SlopeAllowance, BodyHeight - 1 );
	static readonly BBox Column = UprightBox( RoomyHalfWidth, -ColumnHalfHeight, ColumnHalfHeight );

	static BBox UprightBox( float halfWidth, float bottom, float top ) =>
		new( new Vector3( -halfWidth, -halfWidth, bottom ), new Vector3( halfWidth, halfWidth, top ) );

	public static IEnumerable<Vector3> Around( Vector3 centre, IEnumerable<float> radii )
	{
		foreach ( float radius in radii )
			for ( int i = 0; i < SearchDirections; i++ )
				yield return centre + Rotation.FromYaw( i * 360f / SearchDirections ).Forward * radius;
	}

	public static bool IsFreeOfRidersAndScenery( Scene scene, Vector3 feet, IEnumerable<BBox> riderBodies )
	{
		var body = RoomyBody.Translate( feet );
		if ( riderBodies.Any( other => Solids.Touch( other, body ) ) ) return false;
		var hit = scene.Trace.Box( BodyAboveSlopes, feet, feet + Vector3.Up ).WithoutTags( "player", "trigger", "piece" ).Run();
		return !hit.Hit && !hit.StartedSolid;
	}

	public static Vector3 OnTopOfEverything( Course course, Vector3 point )
	{
		float top = course.Ground.IsSolid( point ) ? MathF.Max( point.z, course.Ground.HeightAt( point ) ) : point.z;
		foreach ( var piece in course.Near( Column.Translate( point.WithZ( 0 ) ) ) )
			top = MathF.Max( top, course.BoundsOf( piece.Id ).Maxs.z );
		return point.WithZ( top + OnTopClearance );
	}
}
