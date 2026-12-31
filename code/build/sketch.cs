namespace Overshoot;

/// <summary>Flat lines and see-through walls that can be redrawn as often as the crosshair moves.</summary>
public sealed class Sketch : Component
{
	const float Everywhere = 40000;
	/// <summary>An ordinary mesh keeps the first shape it was drawn with. This kind is meant to change.</summary>
	SceneDynamicObject shape;

	internal static Sketch On( GameObject parent, string name ) => Kit.Child( parent, name, Vector3.Zero, Rotation.Identity ).AddComponent<Sketch>();

	public void Begin()
	{
		GameObject.Enabled = true;
		if ( !shape.IsValid() )
		{
			shape = new SceneDynamicObject( Scene.SceneWorld )
			{
				Material = Material.Load( "materials/dev/primary_white_emissive_trans.vmat" ),
				Bounds = BBox.FromPositionAndSize( Vector3.Zero, Everywhere )
			};
			shape.Flags.CastShadows = false;
		}
		shape.Clear();
		shape.Init( Graphics.PrimitiveType.Triangles );
	}

	/// <summary>A flat stroke seen from above.</summary>
	public void Line( Vector3 a, Vector3 b, float half )
	{
		var side = Vector3.Cross( Vector3.Up, b - a ).Normal * half;
		Quad( a - side, b - side, b + side, a + side );
	}

	public void Circle( Vector3 centre, float radius, float half )
	{
		const int Sides = 32;
		Vector3 Point( int i ) => centre + Rotation.FromYaw( i * 360f / Sides ).Forward * radius;
		for ( int i = 0; i < Sides; i++ ) Line( Point( i ), Point( i + 1 ), half );
	}

	/// <summary>An upright strip along a line, seen from both sides.</summary>
	public void Wall( Vector3 a, Vector3 b, float low, float high )
	{
		Vector3 bottom = Vector3.Up * low, top = Vector3.Up * high;
		Quad( a + bottom, b + bottom, b + top, a + top );
		Quad( b + bottom, a + bottom, a + top, b + top );
	}

	void Quad( Vector3 a, Vector3 b, Vector3 c, Vector3 d )
	{
		foreach ( var p in new[] { a, b, c, c, d, a } )
			shape.AddVertex( new Vertex { Position = p, Normal = Vector3.Up, Tangent = new Vector4( 1, 0, 0, 1 ), Color = Color32.White } );
	}

	public void End( Color tint ) => shape.ColorTint = tint;

	public void Hide()
	{
		if ( this.IsValid() ) GameObject.Enabled = false;
	}

	protected override void OnEnabled() => Reveal( true );
	protected override void OnDisabled() => Reveal( false );
	protected override void OnDestroy() => shape?.Delete();

	void Reveal( bool visible )
	{
		if ( shape.IsValid() ) shape.RenderingEnabled = visible;
	}
}
