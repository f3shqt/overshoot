namespace Overshoot;

/// <summary>A crane driver's remote, in inches, +X forward. The switch, the screen and the aerial
/// light up in the colour of what a click will do.</summary>
public static class RemoteShape
{
	static readonly Color32 Screen = new( 16, 40, 42, 255 );
	static readonly Color32 DeleteLight = new( 240, 78, 56, 255 );
	const float IconHeight = .9f;
	static readonly Vector2 screenCentre = new( 2.65f, 0 );

	public static Facets Make( bool deleting )
	{
		var shape = new Facets();
		var light = deleting ? DeleteLight : Kit.Lamp;
		Case( shape );
		if ( deleting ) Cross( shape, light );
		else MoveArrows( shape, light );
		Switch( shape, light );
		Rod( shape, new( 5.1f, .85f, 0 ), new( 7.3f, .85f, 0 ), .3f, .2f, Kit.Rubber );
		Rod( shape, new( 7.3f, .85f, 0 ), new( 7.6f, .85f, 0 ), .24f, .24f, light );
		return shape;
	}

	static void Case( Facets shape )
	{
		Block( shape, new( -3.4f, -1.3f, -.7f ), new( 4.6f, 1.3f, .7f ), .3f, Kit.Marine );
		Block( shape, new( 4, -1.5f, -.85f ), new( 5.3f, 1.5f, .85f ), .4f, Kit.Rubber );
		Block( shape, new( -4.1f, -1.5f, -.85f ), new( -3, 1.5f, .85f ), .4f, Kit.Rubber );
		Block( shape, new( 1.45f, -1.12f, .66f ), new( 3.85f, 1.12f, .82f ), .15f, Kit.Frame );
		Block( shape, new( 1.6f, -.97f, .8f ), new( 3.7f, .97f, .86f ), .1f, Screen );
	}

	static void Switch( Facets shape, Color32 light )
	{
		Block( shape, new( -.75f, -1, .66f ), new( 1.05f, 1, .84f ), .15f, Kit.Steel );
		Block( shape, new( -.55f, -.8f, .8f ), new( .85f, .8f, 1.12f ), .15f, light );
		foreach ( float x in new[] { -1.5f, -1.95f, -2.4f } )
			Block( shape, new( x, -.7f, .68f ), new( x + .16f, .7f, .73f ), .02f, Kit.Gap );
	}

	static Vector3 OnScreen( Vector2 along, float ahead, float left )
	{
		var p = screenCentre + along * ahead + new Vector2( -along.y, along.x ) * left;
		return new( p.x, p.y, IconHeight );
	}

	static void Cross( Facets shape, Color32 light )
	{
		foreach ( int side in new[] { -1, 1 } )
			Bar( shape, new Vector2( .72f, side * .62f ).Normal, .95f, .14f, light );
	}

	static void Bar( Facets shape, Vector2 along, float reach, float half, Color32 light ) =>
		shape.Quad( OnScreen( along, -reach, -half ), OnScreen( along, reach, -half ), OnScreen( along, reach, half ), OnScreen( along, -reach, half ), light );

	static void MoveArrows( Facets shape, Color32 light )
	{
		foreach ( var along in new Vector2[] { new( 1, 0 ), new( 0, 1 ), new( -1, 0 ), new( 0, -1 ) } )
			shape.Face( OnScreen( along, .85f, 0 ), OnScreen( along, .42f, .3f ), OnScreen( along, .42f, -.3f ), light );
		Bar( shape, new( 1, 0 ), .15f, .15f, light );
	}

	static void Block( Facets shape, Vector3 low, Vector3 high, float cut, Color32 tint )
	{
		var middle = (low + high) / 2;
		var half = (high - low) / 2;
		shape.Plate( middle.x, middle.y, half.x, half.y, cut, low.z, high.z, tint, tint );
	}

	static void Rod( Facets shape, Vector3 from, Vector3 to, float startRadius, float endRadius, Color32 tint )
	{
		const int Sides = 8;
		var turn = Rotation.LookAt( to - from );
		Vector3 Rim( Vector3 centre, float radius, int i )
		{
			float angle = i * MathF.Tau / Sides;
			return centre + (turn.Left * MathF.Cos( angle ) + turn.Up * MathF.Sin( angle )) * radius;
		}
		for ( int i = 0; i < Sides; i++ )
		{
			Vector3 a = Rim( from, startRadius, i ), b = Rim( from, startRadius, i + 1 ), c = Rim( to, endRadius, i + 1 ), d = Rim( to, endRadius, i );
			shape.Quad( a, b, c, d, tint, i % 2 * -8 );
			shape.Face( from, b, a, tint, -12 );
			shape.Face( to, d, c, tint );
		}
	}
}
