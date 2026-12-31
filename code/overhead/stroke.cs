namespace Overshoot;

internal sealed class Stroke
{
	public static readonly Color Ink = new( .05f, .13f, .15f );
	const float EdgeStrength = .7f, EdgeOffset = .85f;
	const float MinVisibleAlpha = .01f, MinDirectionalLength = 1;

	readonly GameObject root;
	readonly LineRenderer line, darkEdge;

	public Stroke( GameObject parent, string name )
	{
		root = Kit.Child( parent, name, Vector3.Zero, Rotation.Identity );
		line = CreateLine( "Line" );
		darkEdge = CreateLine( "Edge" );
		root.Enabled = false;
	}

	LineRenderer CreateLine( string name )
	{
		var renderer = Kit.Child( root, name, Vector3.Zero, Rotation.Identity ).AddComponent<LineRenderer>();
		renderer.UseVectorPoints = true;
		renderer.VectorPoints = new();
		renderer.Face = SceneLineObject.FaceMode.Camera;
		renderer.CastShadows = false;
		renderer.Lighting = false;
		renderer.Opaque = false;
		return renderer;
	}

	public void Draw( IReadOnlyList<Vector3> points, Color tint, float width, float? endAlpha = null )
	{
		if ( points.Count < 2 || tint.a < MinVisibleAlpha )
		{
			Hide();
			return;
		}
		root.Enabled = true;
		DrawLine( line, points, tint, width, endAlpha );
		var aside = AsideOnScreen( points[^1] - points[0] ) * (width * EdgeOffset);
		var edgePoints = points.Select( point => point + aside );
		DrawLine( darkEdge, edgePoints, Ink.WithAlpha( tint.a * EdgeStrength ), width * EdgeStrength, endAlpha * EdgeStrength );
	}

	// Beside the line on screen rather than behind it, so the two never fight over which is in front.
	static Vector3 AsideOnScreen( Vector3 direction )
	{
		if ( direction.Length < MinDirectionalLength ) return Vector3.Down;
		var camera = Session.Current?.Camera;
		return camera.IsValid() ? Vector3.Cross( direction, camera.WorldRotation.Forward ).Normal : Vector3.Zero;
	}

	static void DrawLine( LineRenderer renderer, IEnumerable<Vector3> points, Color tint, float width, float? endAlpha )
	{
		renderer.VectorPoints.Clear();
		renderer.VectorPoints.AddRange( points );
		renderer.Width = width;
		renderer.Color = endAlpha is float alpha ? Gradient.FromColors( new[] { tint, tint.WithAlpha( alpha ) } ) : tint;
	}

	public void Hide()
	{
		if ( root.IsValid() ) root.Enabled = false;
	}
}
