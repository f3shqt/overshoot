namespace Overshoot;

internal static class FacetColours
{
	public static void Recolour( this Facets facets, int index, Color32 colour )
	{
		var vertex = facets.Vertices[index];
		vertex.Color = colour;
		facets.Vertices[index] = vertex;
	}

	public static void GradientQuad( this Facets facets, Vector3 a, Vector3 b, Vector3 c, Vector3 d, Color32 atA, Color32 atB, Color32 atC, Color32 atD, int shade = 0 )
	{
		int first = facets.Vertices.Count;
		facets.Quad( a, b, c, d, atA );
		var vertexColours = new[] { atA, atB, atC, atA, atC, atD };
		for ( int i = 0; i < vertexColours.Length; i++ ) facets.Recolour( first + i, Facets.Shade( vertexColours[i], shade ) );
	}
}
