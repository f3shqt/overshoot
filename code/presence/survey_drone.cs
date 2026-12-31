namespace Overshoot;

public static class SurveyDrone
{
	public const float PinHeight = 24;
	static readonly Dictionary<int, Model> drones = new(), pins = new();

	public static Model DroneFor( int slot ) => Cached( drones, slot, DroneShape );
	public static Model PinFor( int slot ) => Cached( pins, slot, PinShape );

	static Model Cached( Dictionary<int, Model> models, int slot, Func<Color32, Facets> shape )
	{
		if ( models.TryGetValue( slot, out var model ) && model is { IsError: false } ) return model;
		return models[slot] = Model.Builder.AddMesh( shape( SlotPaint.Of( slot ) ).Mesh() ).Create();
	}

	static Facets DroneShape( Color32 paint )
	{
		var facets = new Facets();
		AddHull( facets, paint );
		foreach ( int x in new[] { 1, -1 } )
			foreach ( int y in new[] { 1, -1 } ) AddRotorArm( facets, x, y, paint );
		AddCamera( facets );
		return facets;
	}

	static void AddHull( Facets facets, Color32 paint )
	{
		facets.Plate( 0, 0, 17, 12, 5, -5, 4, Kit.Marine, Kit.Marine );
		facets.Plate( 0, 0, 13, 9, 4, 4, 7.5f, paint, paint );
		facets.Plate( 0, 0, 12, 8, 4, -8, -5, Kit.Frame, Kit.Frame );
	}

	static void AddRotorArm( Facets facets, int x, int y, Color32 paint )
	{
		const int GuardSides = 8;
		const float GuardRadius = 10.5f, HubShare = .22f;
		var hub = new Vector3( x * 23, y * 21, 3 );
		var root = new Vector3( x * 12, y * 8, 0 );
		var arm = hub - root;
		facets.Box( new Transform( (hub + root) / 2, Rotation.LookAt( arm ) ), new Vector3( arm.Length / 2, 1.8f, 1.6f ), Kit.Frame );

		var centre = new Vector2( hub.x, hub.y );
		var guard = new Vector2[GuardSides];
		for ( int i = 0; i < GuardSides; i++ )
		{
			float angle = (i + .5f) * MathF.Tau / GuardSides;
			guard[i] = new Vector2( hub.x + GuardRadius * MathF.Cos( angle ), hub.y + GuardRadius * MathF.Sin( angle ) );
		}
		bool atFront = x > 0;
		facets.Prism( guard, 3.4f, 6, atFront ? paint : Kit.Ivory, Kit.Gap );
		facets.Prism( guard.Select( corner => centre + (corner - centre) * HubShare ).ToArray(), 6, 8.5f, Kit.Steel, Kit.Steel, false );
	}

	static void AddCamera( Facets facets )
	{
		var downwards = Rotation.FromPitch( 35 );
		facets.Box( new Transform( new Vector3( 14, 0, -7 ), downwards ), new Vector3( 6, 5, 4.5f ), Kit.Ivory );
		facets.Box( new Transform( new Vector3( 19, 0, -10.6f ), downwards ), new Vector3( 1.2f, 3.4f, 3 ), Kit.Rubber );
	}

	static Facets PinShape( Color32 paint )
	{
		const int Sides = 6;
		const float HeadRadius = 7, CollarRadius = HeadRadius + 1.4f, TopRadius = 3;
		const float CollarBottom = 17, CollarTop = CollarBottom + 3;
		var facets = new Facets();
		Vector3 Corner( int side, float radius, float height ) =>
			new( radius * MathF.Cos( side * MathF.Tau / Sides ), radius * MathF.Sin( side * MathF.Tau / Sides ), height );
		void AddBand( int side, float lowRadius, float low, float highRadius, float high, Color32 tint, int shade ) =>
			facets.Quad( Corner( side, lowRadius, low ), Corner( side + 1, lowRadius, low ), Corner( side + 1, highRadius, high ), Corner( side, highRadius, high ), tint, shade );

		for ( int side = 0; side < Sides; side++ )
		{
			int shade = side % 2 == 0 ? 0 : -14;
			facets.Face( Vector3.Zero, Corner( side + 1, HeadRadius, CollarBottom ), Corner( side, HeadRadius, CollarBottom ), paint, shade );
			AddBand( side, CollarRadius, CollarBottom, CollarRadius, CollarTop, Kit.Gap, shade );
			AddBand( side, HeadRadius, CollarBottom, CollarRadius, CollarBottom, Kit.Gap, -10 );
			AddBand( side, CollarRadius, CollarTop, TopRadius, PinHeight, paint, shade );
			facets.Face( Vector3.Up * PinHeight, Corner( side, TopRadius, PinHeight ), Corner( side + 1, TopRadius, PinHeight ), paint, 6 );
		}
		return facets;
	}
}
