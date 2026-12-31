namespace Overshoot;

public sealed class Bootstrap : Component
{
	protected override void OnStart()
	{
		var root = new GameObject( true, "Overshoot" ) { NetworkMode = NetworkMode.Never };
		var camera = CreateCamera( root );
		var session = root.AddComponent<Session>();
		session.Camera = camera;
		var builder = root.AddComponent<Builder>();
		var overhead = root.AddComponent<OverheadEditor>();
		var radio = root.AddComponent<Radio>();
		session.Tools = new ITool[] { radio, builder, overhead };
		session.View = overhead.View;
		CreateScreen( root, "HUD", 10 ).AddComponent<Hud>();
		session.Menu = CreateScreen( root, "Menu", 100 ).AddComponent<Menu>();
	}

	static CameraComponent CreateCamera( GameObject root )
	{
		var cameraObject = Kit.Child( root, "Camera", Vector3.Zero, Rotation.Identity );
		var camera = cameraObject.AddComponent<CameraComponent>();
		camera.IsMainCamera = true;
		camera.ZNear = 2;
		camera.ZFar = 40000;
		camera.FieldOfView = Session.PlayFieldOfView;
		camera.BackgroundColor = new Color( .71f, .82f, .84f );
		AddHaze( cameraObject );
		AddAmbientOcclusion( cameraObject );
		AddBloom( cameraObject );
		return camera;
	}

	static void AddHaze( GameObject cameraObject )
	{
		var haze = cameraObject.AddComponent<Fog>();
		haze.Mode = Sandbox.Rendering.FogMode.Distance;
		haze.DistanceRange = new Vector2( 1500, 18000 );
		haze.ColorSource = FogColorSource.Constant;
		haze.Color = new Color( .41f, .61f, .73f );
		haze.MaximumOpacity = .29f;
		haze.FalloffExponent = 1.2f;
	}

	static void AddAmbientOcclusion( GameObject cameraObject )
	{
		var occlusion = cameraObject.AddComponent<AmbientOcclusion>();
		occlusion.Radius = 48;
		occlusion.Intensity = .9f;
	}

	static void AddBloom( GameObject cameraObject )
	{
		var bloom = cameraObject.AddComponent<Bloom>();
		bloom.Strength = .18f;
		bloom.Threshold = .9f;
	}

	static GameObject CreateScreen( GameObject root, string name, int zIndex )
	{
		var screen = Kit.Child( root, name, Vector3.Zero, Rotation.Identity );
		screen.AddComponent<ScreenPanel>().ZIndex = zIndex;
		return screen;
	}
}
