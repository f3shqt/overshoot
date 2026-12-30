namespace Overshoot;

/// <summary>The level being built on: a faint round patch of grid, and a line down to the ground under the part.
/// Every line is a light one with a dark one beside it, so it reads on pale paving and on dark grass.</summary>
internal sealed class WorkGrid
{
	const int Half = 8;
	const float Step = 100;
	readonly GameObject root;
	readonly Sketch light, dark;
	readonly Stroke drop;
	(int, int, float, float) drawn;

	public WorkGrid( GameObject parent )
	{
		root = Kit.Child( parent, "Working height", Vector3.Zero, Rotation.Identity );
		light = new( root, "Light" );
		dark = new( root, "Dark" );
		drop = new( root, "Drop line" );
	}

	public void Hide()
	{
		light.Hide();
		dark.Hide();
		drop.Hide();
		drawn = default;
	}

	public void Show( Course course, Vector3 at, float level, float distance )
	{
		// Doubling steps, so the mesh is not rewritten for every bit of zoom.
		float half = .45f * MathF.Pow( 2, MathF.Round( MathF.Log2( MathF.Max( 300, distance ) / 1500 ) ) );
		var key = ((int)MathF.Round( at.x / Step ), (int)MathF.Round( at.y / Step ), level, half);
		if ( key != drawn )
		{
			drawn = key;
			light.Begin();
			dark.Begin();
			var middle = new Vector3( key.Item1 * Step, key.Item2 * Step, level + .3f );
			for ( int i = -Half; i <= Half; i++ )
			{
				float far = MathF.Sqrt( Half * Half - i * i + 1 ) * Step;
				Line( middle + new Vector3( i * Step, -far, 0 ), middle + new Vector3( i * Step, far, 0 ), half );
				Line( middle + new Vector3( -far, i * Step, 0 ), middle + new Vector3( far, i * Step, 0 ), half );
			}
			light.End( new Color( 1, .96f, .87f, .4f ) );
			dark.End( new Color( .05f, .13f, .15f, .4f ) );
		}
		var from = at.WithZ( level );
		var ground = course.Ground;
		float foot = ground.Solid( from ) ? ground.HeightAt( from ) : course.Preset.Water ?? course.Preset.KillZ;
		if ( level - foot < 5 ) { drop.Hide(); return; }
		drop.Draw( new[] { from, from.WithZ( foot ) }, new Color( 1, .96f, .87f, .95f ), half * 3, distance );
	}

	void Line( Vector3 a, Vector3 b, float half )
	{
		light.Line( a, b, half );
		var side = Vector3.Cross( Vector3.Up, b - a ).Normal * (half * 2);
		dark.Line( a + side, b + side, half );
	}
}

/// <summary>A coloured line in space with a dark edge on its far side from the light. It always faces the camera.</summary>
internal sealed class Stroke
{
	static readonly Color Ink = new( .05f, .13f, .15f );
	readonly GameObject go;
	readonly LineRenderer line, edge;

	public Stroke( GameObject parent, string name )
	{
		go = Kit.Child( parent, name, Vector3.Zero, Rotation.Identity );
		line = Make( "Line" );
		edge = Make( "Edge" );
		go.Enabled = false;
	}

	LineRenderer Make( string name )
	{
		var r = Kit.Child( go, name, Vector3.Zero, Rotation.Identity ).AddComponent<LineRenderer>();
		r.UseVectorPoints = true;
		r.VectorPoints = new();
		r.Face = SceneLineObject.FaceMode.Camera;
		r.CastShadows = false;
		r.Lighting = false;
		r.Opaque = false;
		return r;
	}

	/// <param name="end">Alpha at the last point, when the line should fade along its length.</param>
	public void Draw( IReadOnlyList<Vector3> points, Color tint, float width, float distance, float? end = null )
	{
		if ( points.Count < 2 || tint.a < .01f ) { Hide(); return; }
		go.Enabled = true;
		Set( line, points, tint, width, Vector3.Zero, end );
		var camera = Session.Current?.Camera;
		// Beside the line on screen rather than behind it, so the two never fight over which is in front.
		var aside = camera.IsValid() ? Vector3.Cross( points[^1] - points[0], camera.WorldRotation.Forward ).Normal : Vector3.Zero;
		if ( (points[^1] - points[0]).Length < 1 ) aside = Vector3.Down;
		Set( edge, points, Ink.WithAlpha( tint.a * .7f ), width * .7f, aside * (width * .85f), end * .7f );
	}

	static void Set( LineRenderer r, IReadOnlyList<Vector3> points, Color tint, float width, Vector3 aside, float? end )
	{
		r.VectorPoints.Clear();
		foreach ( var p in points ) r.VectorPoints.Add( p + aside );
		r.Width = width;
		r.Color = end is float last ? Gradient.FromColors( new[] { tint, tint.WithAlpha( last ) } ) : tint;
	}

	public void Hide() { if ( go.IsValid() ) go.Enabled = false; }
}
