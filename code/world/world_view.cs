using Sandbox.Rendering;

namespace Overshoot;

public sealed class WorldView : Component
{
	const int DistantIslandSeed = 97, CloudBankSeed = 331;
	const float CloudDepthBelowKillZ = 20;
	const float SunDiscGlow = 1.6f;

	WorldLook look;
	Course course;
	GroundMesh mesh;
	SceneryView scenery;
	CameraComponent camera;
	bool isShowroom;
	GameObject root, skyDome, cloudBanks, surf;
	GameObject[] chunks = Array.Empty<GameObject>();
	float showroomTime;

	public void Setup( Course course, CameraComponent camera, bool showroom )
	{
		Clear();
		this.course = course;
		this.camera = camera;
		isShowroom = showroom;
		look = Worlds.LookOf( course.Preset );
		root = Kit.Child( GameObject, "World", Vector3.Zero, Rotation.Identity );
		BuildGround();
		BuildSeaOrClouds();
		BuildSky();
		scenery = new SceneryView( root, course );
		if ( course.Preset.Water != null ) BuildEdgeWalls();
		if ( camera.IsValid() ) SetUpCamera( camera, look.Sky );
		course.Applied += OnApplied;
	}

	protected override void OnDestroy() => Clear();

	void Clear()
	{
		if ( course != null ) course.Applied -= OnApplied;
		course = null;
		// Colliders must be gone before the next world arrives in the same frame.
		if ( root.IsValid() ) { root.Enabled = false; root.Destroy(); }
		root = skyDome = cloudBanks = surf = null;
		scenery = null;
		chunks = Array.Empty<GameObject>();
	}

	void OnApplied( Change change )
	{
		if ( change.Terrain.Length > 0 ) ReshapeGround( change.Terrain );
		if ( change.HiddenScenery.Length + change.ShownScenery.Length > 0 ) scenery.HideCleared();
	}

	void ReshapeGround( GroundEdit[] edits )
	{
		// Collision is replaced here too, so nobody stands on ground that is no longer there.
		foreach ( int chunk in edits.SelectMany( edit => mesh.ChunksTouching( edit.Vertex ) ).Distinct() ) BuildChunk( chunk );
		scenery.FollowGround();
		if ( course.Preset.Water is not float seaLevel || !surf.IsValid() || !edits.Any( edit => MovesShoreline( edit, seaLevel ) ) ) return;
		surf.Destroy();
		BuildSurf( seaLevel );
	}

	bool MovesShoreline( GroundEdit edit, float seaLevel )
	{
		var (x, y) = course.Ground.VertexAt( edit.Vertex );
		float presetHeight = course.Ground.BaseHeight( x, y );
		float lowest = presetHeight + Math.Min( edit.StepsBefore, edit.StepsAfter ) * Ground.Step, highest = presetHeight + Math.Max( edit.StepsBefore, edit.StepsAfter ) * Ground.Step;
		return lowest < seaLevel + 5 && highest > seaLevel - 60;
	}

	void BuildGround()
	{
		mesh = new GroundMesh( look, course.Ground );
		chunks = new GameObject[mesh.ChunksAcross * mesh.ChunksAcross];
		for ( int i = 0; i < chunks.Length; i++ ) BuildChunk( i );
	}

	void BuildChunk( int index )
	{
		var facets = mesh.BuildChunk( index );
		var chunk = chunks[index];
		if ( facets.Indices.Count == 0 )
		{
			if ( chunk.IsValid() ) chunk.Destroy();
			chunks[index] = null;
			return;
		}
		if ( !chunk.IsValid() )
		{
			chunks[index] = chunk = Kit.Child( root, "Ground " + index, Vector3.Zero, Rotation.Identity );
			chunk.Tags.Add( "ground" );
		}
		var model = Model.Builder.AddMesh( facets.Mesh() ).AddCollisionMesh( facets.Positions, facets.Indices ).Create();
		chunk.GetOrAddComponent<ModelRenderer>().Model = model;
		var collider = chunk.GetOrAddComponent<ModelCollider>();
		collider.Static = true;
		collider.Model = model;
	}

	void BuildSeaOrClouds()
	{
		if ( course.Preset.Water is float seaLevel )
		{
			AddBackdrop( root, Sea.Water( course.Ground, seaLevel ), "Sea" );
			BuildSurf( seaLevel );
		}
		else AddBackdrop( root, Sea.Clouds( course.Preset.KillZ - CloudDepthBelowKillZ ), "Cloud sea" );
	}

	void BuildSurf( float seaLevel ) => surf = AddBackdrop( root, Sea.Surf( course.Ground, seaLevel ), "Surf" );

	void BuildSky()
	{
		var sun = Kit.Child( root, "Sun", Vector3.Up * 1000, look.Sky.SunlightDirection ).AddComponent<DirectionalLight>();
		sun.LightColor = look.Sky.Sunlight;
		sun.SkyColor = look.Sky.SkyLight;
		sun.Shadows = true;
		sun.ShadowCascadeCount = 3;
		root.AddComponent<AmbientLight>().Color = look.Sky.Ambient;
		skyDome = AddBackdrop( root, Horizon.Dome( look.Sky ), "Sky" );
		var sunDisc = AddBackdrop( skyDome, Horizon.SunDisc( look.Sky ), "Sun disc" );
		sunDisc.GetComponent<ModelRenderer>().Tint = Color.White * SunDiscGlow;
		AddBackdrop( root, Horizon.DistantIslands( look, DistantIslandSeed ), "Distant islands" );
		cloudBanks = AddBackdrop( root, Horizon.CloudBanks( CloudBankSeed ), "Clouds" );
	}

	static GameObject AddBackdrop( GameObject parent, Facets facets, string name )
	{
		var backdrop = Kit.Child( parent, name, Vector3.Zero, Rotation.Identity );
		if ( facets.Vertices.Count == 0 ) return backdrop;
		var renderer = backdrop.AddComponent<ModelRenderer>();
		renderer.Model = Model.Builder.AddMesh( facets.Mesh( "materials/default/vertex_color.vmat" ) ).Create();
		renderer.RenderType = ModelRenderer.ShadowRenderType.Off;
		return backdrop;
	}

	void BuildEdgeWalls()
	{
		const float thickness = 100, depth = 2000;
		float extent = course.Ground.Extent, height = course.Preset.Ceiling + 2 * depth;
		for ( int side = 0; side < 4; side++ )
		{
			var turn = Rotation.FromYaw( side * 90 );
			var wall = Kit.Child( root, "Edge", turn * new Vector3( extent + 45, 0, height / 2 - depth ), turn ).AddComponent<BoxCollider>();
			wall.Scale = new Vector3( thickness, extent * 2 + 2 * thickness, height );
			wall.Static = true;
			wall.Friction = 0;
		}
	}

	static void SetUpCamera( CameraComponent camera, SkyLook sky )
	{
		camera.BackgroundColor = new Color( sky.Horizon.r / 255f, sky.Horizon.g / 255f, sky.Horizon.b / 255f );
		camera.ZNear = 2;
		camera.ZFar = Horizon.FarClip;
		var haze = camera.GameObject.GetOrAddComponent<Fog>();
		haze.Mode = FogMode.Distance;
		// Never more than a light haze, so a landing 6000 inches away keeps its edges.
		haze.DistanceRange = new Vector2( 1500, 24000 );
		haze.ColorSource = FogColorSource.Constant;
		haze.Color = sky.Haze;
		haze.MaximumOpacity = .34f;
		haze.FalloffExponent = .9f;
		var occlusion = camera.GameObject.GetOrAddComponent<AmbientOcclusion>();
		occlusion.Radius = 48;
		occlusion.Intensity = .8f;
		var bloom = camera.GameObject.GetOrAddComponent<Bloom>();
		bloom.Strength = .14f;
		bloom.Threshold = 1;
	}

	protected override void OnUpdate()
	{
		if ( course == null || !root.IsValid() ) return;
		float time = Time.Now;
		if ( surf.IsValid() ) surf.LocalScale = new Vector3( 1 + .0009f * MathF.Sin( time * .85f ), 1 + .0007f * MathF.Sin( time ), 1 );
		if ( cloudBanks.IsValid() ) cloudBanks.LocalRotation = Rotation.FromYaw( time * .053f );
		scenery.Rock( time );
		if ( isShowroom && camera.IsValid() ) SwingShowroomCamera();
	}

	void SwingShowroomCamera()
	{
		showroomTime += Time.Delta;
		var (position, rotation) = look.Menu.CameraPose( 9 * MathF.Sin( showroomTime * .06f ) );
		camera.WorldPosition = position + Vector3.Up * (40 * MathF.Sin( showroomTime * .11f ));
		camera.WorldRotation = rotation;
		camera.FieldOfView = look.Menu.FieldOfView;
	}

	protected override void OnPreRender()
	{
		if ( skyDome.IsValid() && camera.IsValid() ) skyDome.WorldPosition = camera.WorldPosition;
	}
}
