namespace Overshoot;

/// <summary>The only object in the startup scene. Each machine builds the rest locally.</summary>
public sealed class Bootstrap : Component
{
	protected override void OnStart()
	{
		var root = new GameObject( true, "Overshoot" ) { NetworkMode = NetworkMode.Never };
		var lens = Kit.Child( root, "Camera", Vector3.Zero, Rotation.Identity );
		var camera = lens.AddComponent<CameraComponent>();
		camera.IsMainCamera = true;
		camera.ZNear = 2;
		camera.ZFar = 40000;
		camera.FieldOfView = 80;
		camera.BackgroundColor = new Color( .71f, .82f, .84f );
		// WorldView may retune the haze for its own world.
		var haze = lens.AddComponent<Fog>();
		haze.Mode = Sandbox.Rendering.FogMode.Distance;
		haze.DistanceRange = new Vector2( 1500, 18000 );
		haze.ColorSource = FogColorSource.Constant;
		haze.Color = new Color( .41f, .61f, .73f );
		haze.MaximumOpacity = .29f;
		haze.FalloffExponent = 1.2f;
		var shade = lens.AddComponent<AmbientOcclusion>();
		shade.Radius = 48;
		shade.Intensity = .9f;
		var bloom = lens.AddComponent<Bloom>();
		bloom.Strength = .18f;
		bloom.Threshold = .9f;

		var session = root.AddComponent<Session>();
		session.Camera = camera;
		root.AddComponent<Builder>();
		root.AddComponent<HeldRemote>();
		root.AddComponent<OverheadEditor>();
		root.AddComponent<Radio>();
		var hud = Kit.Child( root, "HUD", Vector3.Zero, Rotation.Identity );
		hud.AddComponent<ScreenPanel>().ZIndex = 10;
		hud.AddComponent<Hud>();
		var menu = Kit.Child( root, "Menu", Vector3.Zero, Rotation.Identity );
		menu.AddComponent<ScreenPanel>().ZIndex = 100;
		session.Menu = menu.AddComponent<Menu>();
	}
}
