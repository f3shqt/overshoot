namespace Overshoot;

/// <summary>Which riders have to go back.</summary>
public static class ResetZones
{
	/// <summary>Swept test of an upright body whose feet travel between two points, so nobody is too fast for a thin zone.</summary>
	public static bool Touched( Course course, Vector3 feetFrom, Vector3 feetTo, BBox body )
	{
		var path = new BBox( Vector3.Min( feetFrom, feetTo ) + body.Mins, Vector3.Max( feetFrom, feetTo ) + body.Maxs );
		return course.Near( path ).Any( p => p.Info.Zone && Solids.Crosses( Around( p, body ), feetFrom, feetTo ) );
	}

	/// <summary>Everywhere the feet can be while the body touches the zone. Zones only stand in quarter turns, like their bounds.</summary>
	static BBox Around( Piece zone, BBox body )
	{
		var bounds = Solids.Bounds( zone );
		return new( bounds.Mins - body.Maxs, bounds.Maxs - body.Mins );
	}
}
