namespace Overshoot;

internal static class Polygon
{
	public static List<Vector3> ClipToPositive( IReadOnlyList<Vector3> corners, Func<Vector3, float> valueAt )
	{
		var kept = new List<Vector3>();
		for ( int i = 0; i < corners.Count; i++ )
		{
			Vector3 corner = corners[i], next = corners[(i + 1) % corners.Count];
			float value = valueAt( corner ), nextValue = valueAt( next );
			bool isInside = value >= 0, isNextInside = nextValue >= 0;
			if ( isInside ) kept.Add( corner );
			if ( isInside != isNextInside ) kept.Add( Vector3.Lerp( corner, next, value / (value - nextValue) ) );
		}
		return kept;
	}

	public static IEnumerable<(Vector3 A, Vector3 B, Vector3 C)> Triangles( IReadOnlyList<Vector3> corners )
	{
		for ( int i = 1; i < corners.Count - 1; i++ ) yield return (corners[0], corners[i], corners[i + 1]);
	}
}
