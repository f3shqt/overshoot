using Sandbox.Rendering;

namespace Overshoot;

/// <summary>Put on the root of each preset rock, tree and prop. Index is its place in WorldPreset.Scenery.</summary>
public sealed class SceneryTag : Component { public int Index { get; set; } }

/// <summary>Draws one world on this machine: ground, water or cloud, sky and scenery. The course is only read.</summary>
public sealed class WorldView : Component
{
	const string Glossy = "materials/default/vertex_color.vmat";
	public static WorldView Current { get; private set; }
	public Course Course { get; private set; }
	public bool Showroom { get; private set; }

	WorldLook look;
	GroundMesh mesh;
	CameraComponent camera;
	GameObject root, dome, banks, surf;
	GameObject[] chunks = Array.Empty<GameObject>();
	readonly List<(GameObject Go, float Above)> scenery = new();
	readonly List<(GameObject Go, float Z)> afloat = new();
	float shotTime;

	/// <summary>Build everything for this course. Calling it again replaces the previous world.</summary>
	public void Setup( Course course, CameraComponent camera, bool showroom )
	{
		Clear();
		Current = this;
		Course = course;
		Showroom = showroom;
		this.camera = camera;
		look = Worlds.LookOf( course.Preset );
		root = Kit.Child( GameObject, "World", Vector3.Zero, Rotation.Identity );
		mesh = new GroundMesh( look, course.Ground );
		chunks = new GameObject[mesh.Across * mesh.Across];
		for ( int i = 0; i < chunks.Length; i++ ) BuildChunk( i );
		if ( course.Preset.Water is float level )
		{
			WaterSheet( Horizon.Sea( course.Ground, level ), "Sea" );
			surf = WaterSheet( Horizon.Surf( course.Ground, level ), "Surf" );
		}
		else Backdrop( root, Horizon.CloudSea( course.Preset.KillZ - 20 ), "Cloud sea" );
		Sky();
		Plant();
		Edge();
		if ( camera.IsValid() ) Lens( camera, look.Sky );
		course.Applied += OnApplied;
	}

	protected override void OnDestroy()
	{
		Clear();
		if ( Current == this ) Current = null;
	}

	void Clear()
	{
		if ( Course != null ) Course.Applied -= OnApplied;
		Course = null;
		// Colliders must be gone before the next world arrives in the same frame.
		if ( root.IsValid() ) { root.Enabled = false; root.Destroy(); }
		root = dome = banks = surf = null;
		chunks = Array.Empty<GameObject>();
		scenery.Clear();
		afloat.Clear();
	}

	void OnApplied( Change change )
	{
		if ( change.Terrain.Length > 0 )
		{
			var dirty = new HashSet<int>();
			bool shore = false;
			float level = Course.Preset.Water ?? float.MinValue;
			int across = Course.Ground.Cells + 1;
			foreach ( var t in change.Terrain )
			{
				dirty.UnionWith( mesh.ChunksOf( t.Vertex ) );
				float basis = Course.Ground.Base( t.Vertex % across, t.Vertex / across );
				float low = basis + Math.Min( t.Before, t.After ) * Ground.Step, high = basis + Math.Max( t.Before, t.After ) * Ground.Step;
				shore |= low < level + 5 && high > level - 60;
			}
			// Collision is replaced here too, so nobody stands on ground that is no longer there.
			foreach ( int i in dirty ) BuildChunk( i );
			foreach ( var (go, above) in scenery )
			{
				if ( !go.IsValid() ) continue;
				var p = go.LocalPosition;
				float z = Course.Ground.HeightAt( p ) + above;
				if ( MathF.Abs( z - p.z ) > .01f ) go.LocalPosition = p.WithZ( z );
			}
			if ( shore && surf.IsValid() )
			{
				surf.Destroy();
				surf = WaterSheet( Horizon.Surf( Course.Ground, level ), "Surf" );
			}
		}
		if ( change.Hidden.Length + change.Shown.Length > 0 ) ShowScenery();
	}

	void BuildChunk( int index )
	{
		var facets = mesh.Build( index );
		var go = chunks[index];
		if ( facets.Indices.Count == 0 )
		{
			if ( go.IsValid() ) go.Destroy();
			chunks[index] = null;
			return;
		}
		if ( !go.IsValid() )
		{
			chunks[index] = go = Kit.Child( root, "Ground " + index, Vector3.Zero, Rotation.Identity );
			go.Tags.Add( "ground" );
		}
		var model = Model.Builder.AddMesh( facets.Mesh() ).AddCollisionMesh( facets.Positions, facets.Indices ).Create();
		go.GetOrAddComponent<ModelRenderer>().Model = model;
		var collider = go.GetOrAddComponent<ModelCollider>();
		collider.Static = true;
		collider.Model = model;
	}

	/// <summary>Constant colour scenery that neither casts nor needs shadows.</summary>
	static GameObject Backdrop( GameObject parent, Facets facets, string name, float glow = 1, string material = Glossy )
	{
		var go = Kit.Child( parent, name, Vector3.Zero, Rotation.Identity );
		if ( facets.Vertices.Count == 0 ) return go;
		var renderer = go.AddComponent<ModelRenderer>();
		renderer.Model = Model.Builder.AddMesh( facets.Mesh( material ) ).Create();
		renderer.RenderType = ModelRenderer.ShadowRenderType.Off;
		if ( glow != 1 ) renderer.Tint = Color.White * glow;
		return go;
	}

	/// <summary>Matte, because the engine's screen reflections leave torn patches under the islands and ships.</summary>
	GameObject WaterSheet( Facets facets, string name ) => Backdrop( root, facets, name, material: Facets.Matte );

	void Sky()
	{
		var sun = Kit.Child( root, "Sun", Vector3.Up * 1000, look.Sky.Sun ).AddComponent<DirectionalLight>();
		sun.LightColor = look.Sky.Light;
		sun.SkyColor = look.Sky.Fill;
		sun.Shadows = true;
		sun.ShadowCascadeCount = 3;
		root.AddComponent<AmbientLight>().Color = look.Sky.Ambient;
		dome = Backdrop( root, Horizon.Dome( look.Sky ), "Sky" );
		Backdrop( dome, Horizon.Sun( look.Sky ), "Sun disc", 1.6f );
		Backdrop( root, Horizon.Peaks( look, 97 ), "Distant islands" );
		banks = Backdrop( root, Horizon.Banks( 331 ), "Clouds" );
	}

	void Plant()
	{
		var grove = Kit.Child( root, "Scenery", Vector3.Zero, Rotation.Identity );
		var ground = Course.Ground;
		var items = Course.Preset.Scenery;
		int lights = 0;
		for ( int i = 0; i < items.Count; i++ )
		{
			var item = items[i];
			var go = Kit.Place( grove, item.Model, item.Position, Rotation.FromYaw( item.Yaw ) );
			go.LocalScale = Vector3.One * item.Scale;
			go.AddComponent<SceneryTag>().Index = i;
			go.Tags.Add( "scenery" );
			scenery.Add( Planter.Floats( item.Model ) ? default : (go, item.Position.z - BaseHeight( ground, item.Position )) );
			switch ( item.Model )
			{
				case "tall_pine": Solid( go, new( 18, 18, 124 ), 58 ); break;
				case "shore_pine": Solid( go, new( 16, 16, 104 ), 48 ); break;
				case "slate_outcrop": Solid( go, new( 99, 76, 92 ), 42 ); break;
				case "slate_stones": Solid( go, new( 64, 44, 28 ), 12 ); break;
				case "work_lamp":
					Solid( go, new( 9, 9, 80 ), 40 );
					if ( lights++ < 12 ) Kit.Glow( go, new Vector3( 18, 0, 70 ), new Color( 1, .62f, .26f ) * 2.2f, 190 );
					break;
				case "harbor_beacon":
					Solid( go, new( 140, 140, 24 ), 8 );
					Solid( go, new( 97, 97, 350 ), 175 );
					Kit.Glow( go, Vector3.Up * 354, new Color( 1, .58f, .22f ) * 5, 420 );
					break;
				case "bell_buoy": case "coastal_freighter": afloat.Add( (go, item.Position.z) ); break;
			}
		}
		// Keep the list index equal to the scenery index.
		for ( int i = 0; i < scenery.Count; i++ ) if ( scenery[i].Go == null ) scenery[i] = (null, 0);
		tagged = grove;
		ShowScenery();
		foreach ( var (go, above) in scenery )
			if ( go.IsValid() ) go.LocalPosition = go.LocalPosition.WithZ( ground.HeightAt( go.LocalPosition ) + above );
	}

	GameObject tagged;

	static void Solid( GameObject go, Vector3 size, float middle ) => Kit.Contact( go, "Contact", Vector3.Up * middle, size );

	/// <summary>Height of the untouched preset, so a loaded world with edits still seats its trees correctly.</summary>
	static float BaseHeight( Ground g, Vector3 p )
	{
		float u = Math.Clamp( (p.x + g.Extent) / Ground.Cell, 0, g.Cells - .001f ), v = Math.Clamp( (p.y + g.Extent) / Ground.Cell, 0, g.Cells - .001f );
		int i = (int)u, j = (int)v;
		u -= i;
		v -= j;
		float a = g.Base( i, j ), b = g.Base( i + 1, j ), c = g.Base( i + 1, j + 1 ), d = g.Base( i, j + 1 );
		return a + (u >= v ? b - a : c - d) * u + (u >= v ? c - b : d - a) * v;
	}

	void ShowScenery()
	{
		if ( !tagged.IsValid() ) return;
		for ( int i = 0; i < scenery.Count; i++ )
		{
			var go = scenery[i].Go;
			if ( !go.IsValid() ) continue;
			bool keep = !Course.HiddenScenery.Contains( i );
			if ( go.Enabled != keep ) go.Enabled = keep;
		}
	}

	/// <summary>Tall soft walls at the end of the grid. Off the beaches the sea bed drops away long before them.</summary>
	void Edge()
	{
		float e = Course.Ground.Extent, height = Course.Preset.Ceiling + 4000;
		if ( Course.Preset.Water == null ) return;
		for ( int i = 0; i < 4; i++ )
		{
			var turn = Rotation.FromYaw( i * 90 );
			var wall = Kit.Child( root, "Edge", turn * new Vector3( e + 45, 0, height / 2 - 2000 ), turn ).AddComponent<BoxCollider>();
			wall.Scale = new Vector3( 100, e * 2 + 200, height );
			wall.Static = true;
			wall.Friction = 0;
		}
	}

	static void Lens( CameraComponent camera, SkyLook sky )
	{
		camera.BackgroundColor = new Color( sky.Horizon.r / 255f, sky.Horizon.g / 255f, sky.Horizon.b / 255f );
		camera.ZNear = 2;
		camera.ZFar = Horizon.Clip;
		var mist = camera.GameObject.GetOrAddComponent<Fog>();
		mist.Mode = FogMode.Distance;
		// Never more than a light haze, so a landing 6000 inches away keeps its edges.
		mist.DistanceRange = new Vector2( 1500, 24000 );
		mist.ColorSource = FogColorSource.Constant;
		mist.Color = sky.Haze;
		mist.MaximumOpacity = .34f;
		mist.FalloffExponent = .9f;
		var occlusion = camera.GameObject.GetOrAddComponent<AmbientOcclusion>();
		occlusion.Radius = 48;
		occlusion.Intensity = .8f;
		var bloom = camera.GameObject.GetOrAddComponent<Bloom>();
		bloom.Strength = .14f;
		bloom.Threshold = 1;
	}

	/// <summary>Camera place for a framing. Turn swings it round the target.</summary>
	internal static (Vector3 From, Rotation Look) Frame( Shot shot, float turn = 0 )
	{
		var from = shot.Target + Rotation.FromYaw( shot.Yaw + turn ).Forward * shot.Distance + Vector3.Up * shot.Height;
		return (from, Rotation.LookAt( (shot.Target - from).Normal ));
	}

	protected override void OnUpdate()
	{
		if ( Course == null || !root.IsValid() ) return;
		float t = Time.Now;
		if ( surf.IsValid() ) surf.LocalScale = new Vector3( 1 + .0009f * MathF.Sin( t * .85f ), 1 + .0007f * MathF.Sin( t ), 1 );
		if ( banks.IsValid() ) banks.LocalRotation = Rotation.FromYaw( t * .053f );
		for ( int i = 0; i < afloat.Count; i++ )
		{
			var (go, z) = afloat[i];
			if ( !go.IsValid() ) continue;
			bool ship = go.Name == "coastal_freighter";
			float beat = t * (ship ? .5f : 1.4f) + i * 1.76f, sway = ship ? .5f : 4;
			go.LocalPosition = go.LocalPosition.WithZ( z + 2 * MathF.Cos( beat ) );
			go.LocalRotation = Rotation.FromYaw( Course.Preset.Scenery[go.GetComponent<SceneryTag>().Index].Yaw ) * Rotation.From( sway * MathF.Sin( beat ), 0, sway * .7f * MathF.Cos( beat * 1.4f ) );
		}
		if ( !Showroom || !camera.IsValid() ) return;
		shotTime += Time.Delta;
		var (from, turn) = Frame( look.Menu, 9 * MathF.Sin( shotTime * .06f ) );
		camera.WorldPosition = from + Vector3.Up * (40 * MathF.Sin( shotTime * .11f ));
		camera.WorldRotation = turn;
		camera.FieldOfView = look.Menu.Fov;
	}

	protected override void OnPreRender()
	{
		if ( dome.IsValid() && camera.IsValid() ) dome.WorldPosition = camera.WorldPosition;
	}
}
