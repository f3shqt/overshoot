namespace Overshoot;

public sealed class Shell
{
	const float MinEdgeLength = .004f;
	const float MinAverageThickness = .03f;
	const float NearlyStraightOffset = .05f;
	const float MinDoubledTriangleArea = .002f, MinTriangleThickness = .01f;

	readonly record struct Face( Vector3[] Ring, Color32 Tint );
	readonly List<Face> faces = new();

	public void Add( Color32 tint, params Vector3[] anticlockwiseFromOutside ) => faces.Add( new( anticlockwiseFromOutside, tint ) );

	public Facets ToFacets()
	{
		var corners = new WeldedCorners( faces.Select( face => face.Ring ) );
		var facets = new Facets();
		foreach ( var face in faces ) AddFace( facets, face, corners );
		return facets;
	}

	static void AddFace( Facets facets, Face face, WeldedCorners corners )
	{
		var normal = NormalOf( face.Ring );
		bool hasCollapsed = normal.LengthSquared < .5f;
		if ( hasCollapsed || IsHairline( face.Ring ) ) return;
		var ring = Stitched( face.Ring, corners );
		if ( ring.Count < 3 ) return;

		// A nearly straight corner would leave a sliver in a fan from a corner. A fan from the centre has none.
		bool fanFromCentre = HasNearlyStraightCorner( ring );
		var hub = fanFromCentre ? CentreOf( face.Ring ) : ring[0];
		int first = fanFromCentre ? 0 : 1, last = fanFromCentre ? ring.Count - 1 : ring.Count - 2;
		for ( int i = first; i <= last; i++ )
			AddTriangle( facets, hub, ring[i], ring[(i + 1) % ring.Count], normal, face.Tint );
	}

	static Vector3 NormalOf( Vector3[] ring )
	{
		var sum = Vector3.Zero;
		for ( int i = 1; i + 1 < ring.Length; i++ ) sum += Vector3.Cross( ring[i] - ring[0], ring[i + 1] - ring[0] );
		return sum.Normal;
	}

	static bool IsHairline( Vector3[] ring )
	{
		float area = 0, reach = 0;
		for ( int i = 1; i < ring.Length; i++ )
		{
			reach = MathF.Max( reach, (ring[i] - ring[0]).Length );
			if ( i > 1 ) area += Vector3.Cross( ring[i - 1] - ring[0], ring[i] - ring[0] ).Length / 2;
		}
		return area < MinAverageThickness * reach;
	}

	static List<Vector3> Stitched( Vector3[] ring, WeldedCorners corners )
	{
		var stitched = new List<Vector3>();
		for ( int i = 0; i < ring.Length; i++ )
		{
			var from = ring[i];
			var to = ring[(i + 1) % ring.Length];
			if ( (to - from).Length < MinEdgeLength ) continue;
			stitched.Add( from );
			stitched.AddRange( corners.Between( from, to ) );
		}
		return stitched;
	}

	static bool HasNearlyStraightCorner( List<Vector3> ring )
	{
		if ( ring.Count <= 3 ) return false;
		for ( int i = 0; i < ring.Count; i++ )
		{
			Vector3 before = ring[i], corner = ring[(i + 1) % ring.Count], after = ring[(i + 2) % ring.Count];
			if ( Vector3.Cross( corner - before, after - before ).Length < NearlyStraightOffset * (after - before).Length ) return true;
		}
		return false;
	}

	static Vector3 CentreOf( Vector3[] ring )
	{
		var centre = Vector3.Zero;
		foreach ( var corner in ring ) centre += corner / ring.Length;
		return centre;
	}

	static void AddTriangle( Facets facets, Vector3 a, Vector3 b, Vector3 c, Vector3 panelNormal, Color32 tint )
	{
		float reach = MathF.Max( (b - a).Length, (c - a).Length );
		bool isTooThinToSee = Vector3.Cross( b - a, c - a ).Length < MathF.Max( MinDoubledTriangleArea, MinTriangleThickness * reach );
		if ( isTooThinToSee ) return;
		facets.Face( a, b, c, tint );
		for ( int i = facets.Vertices.Count - 3; i < facets.Vertices.Count; i++ )
			facets.Vertices[i] = facets.Vertices[i] with { Normal = panelNormal };
	}
}
