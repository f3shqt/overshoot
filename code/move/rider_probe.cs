namespace Overshoot;

public static class RiderProbe
{
	const float InsideSolid = float.PositiveInfinity, NoGround = float.NegativeInfinity;
	static readonly BBox GroundFeeler = new( new Vector3( -4, -4, 0 ), new Vector3( 4, 4, 2 ) );

	public static SceneTrace TraceAround( this GameObject rider, BBox box, Vector3 from, Vector3 to ) =>
		rider.Scene.Trace.Box( box, from, to ).IgnoreGameObjectHierarchy( rider ).WithoutTags( "player", "trigger" );

	public static float GroundOffset( this GameObject rider, Vector3 point, float searchUp, float searchDown )
	{
		var hit = rider.TraceAround( GroundFeeler, point + Vector3.Up * (searchUp + 1), point - Vector3.Up * (searchDown + 1) ).Run();
		if ( hit.StartedSolid ) return InsideSolid;
		return hit.Hit ? hit.EndPosition.z - point.z : NoGround;
	}
}
