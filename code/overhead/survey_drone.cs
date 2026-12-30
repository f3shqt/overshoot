namespace Overshoot;

/// <summary>The small machine that stands for a friend who is looking from above, and the pin that marks what they look
/// at. Plain facets in the kit's paint, with the player's colour on top where others see it.</summary>
public static class SurveyDrone
{
	public const float PinHeight = 24;
	static readonly Dictionary<int, Model> drones = new(), pins = new();

	static Color32 Paint( int slot ) => slot switch
	{
		0 => new( 255, 183, 54, 255 ), 1 => new( 61, 228, 255, 255 ), 2 => new( 171, 237, 75, 255 ), _ => new( 255, 106, 153, 255 )
	};

	public static Model For( int slot ) => Cached( drones, slot, Body );
	public static Model Pin( int slot ) => Cached( pins, slot, Marker );

	static Model Cached( Dictionary<int, Model> models, int slot, Func<Color32, Facets> make )
	{
		if ( models.TryGetValue( slot, out var model ) && model is { IsError: false } ) return model;
		return models[slot] = Model.Builder.AddMesh( make( Paint( slot ) ).Mesh() ).Create();
	}

	/// <summary>About 64 across, facing +X. Four stubby arms, a round lens and one stripe down the back.</summary>
	public static Facets Body( Color32 paint )
	{
		var f = new Facets();
		// Hull: a low box with clipped corners, darker below.
		f.Plate( 0, 0, 17, 12, 5, -5, 4, Kit.Marine, Kit.Marine );
		f.Plate( 0, 0, 13, 9, 4, 4, 7.5f, paint, paint );
		f.Plate( 0, 0, 12, 8, 4, -8, -5, Kit.Frame, Kit.Frame );
		for ( int i = 0; i < 4; i++ )
		{
			int x = i < 2 ? 1 : -1, y = i % 2 == 0 ? 1 : -1;
			var hub = new Vector3( x * 23, y * 21, 3 );
			var root = new Vector3( x * 12, y * 8, 0 );
			var way = hub - root;
			f.Box( new Transform( (hub + root) / 2, Rotation.LookAt( way ) ), new Vector3( way.Length / 2, 1.8f, 1.6f ), Kit.Frame );
			// A flat eight-sided guard with a bright rim reads as a rotor from any side.
			var ring = new Vector2[8];
			for ( int k = 0; k < 8; k++ ) ring[k] = new Vector2( hub.x + 10.5f * MathF.Cos( (k + .5f) * MathF.Tau / 8 ), hub.y + 10.5f * MathF.Sin( (k + .5f) * MathF.Tau / 8 ) );
			f.Prism( ring, 3.4f, 6, x > 0 ? paint : Kit.Ivory, Kit.Gap );
			f.Prism( ring.Select( p => new Vector2( hub.x, hub.y ) + (p - new Vector2( hub.x, hub.y )) * .22f ).ToArray(), 6, 8.5f, Kit.Steel, Kit.Steel, false );
		}
		// The lens looks forward and down.
		f.Box( new Transform( new Vector3( 14, 0, -7 ), Rotation.FromPitch( 35 ) ), new Vector3( 6, 5, 4.5f ), Kit.Ivory );
		f.Box( new Transform( new Vector3( 19, 0, -10.6f ), Rotation.FromPitch( 35 ) ), new Vector3( 1.2f, 3.4f, 3 ), Kit.Rubber );
		return f;
	}

	/// <summary>A solid pin standing on its point, with a dark collar so that it shows on pale ground.</summary>
	public static Facets Marker( Color32 paint )
	{
		var f = new Facets();
		const float Wide = 7, Neck = 17;
		Vector3 P( int i, float r, float z ) => new( r * MathF.Cos( i * MathF.Tau / 6 ), r * MathF.Sin( i * MathF.Tau / 6 ), z );
		for ( int i = 0; i < 6; i++ )
		{
			int shade = i % 2 == 0 ? 0 : -14;
			f.Face( Vector3.Zero, P( i + 1, Wide, Neck ), P( i, Wide, Neck ), paint, shade );
			f.Quad( P( i, Wide + 1.4f, Neck ), P( i + 1, Wide + 1.4f, Neck ), P( i + 1, Wide + 1.4f, Neck + 3 ), P( i, Wide + 1.4f, Neck + 3 ), Kit.Gap, shade );
			f.Quad( P( i, Wide, Neck ), P( i + 1, Wide, Neck ), P( i + 1, Wide + 1.4f, Neck ), P( i, Wide + 1.4f, Neck ), Kit.Gap, -10 );
			f.Quad( P( i, Wide + 1.4f, Neck + 3 ), P( i + 1, Wide + 1.4f, Neck + 3 ), P( i + 1, 3, PinHeight ), P( i, 3, PinHeight ), paint, shade );
			f.Face( Vector3.Up * PinHeight, P( i, 3, PinHeight ), P( i + 1, 3, PinHeight ), paint, 6 );
		}
		return f;
	}
}
