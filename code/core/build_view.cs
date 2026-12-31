namespace Overshoot;

public static class BuildView
{
	const float OnFootReach = 900, OverheadReach = 60000;

	public static bool Overhead { get; internal set; }
	internal static Ray CursorRay { get; set; }
	public static bool AcceptsClicks { get; internal set; } = true;
	public static float Reach => Overhead ? OverheadReach : OnFootReach;

	public static Ray Aim( CameraComponent camera ) => Overhead ? CursorRay : new Ray( camera.WorldPosition, camera.WorldRotation.Forward );

	internal static void Reset()
	{
		Overhead = false;
		AcceptsClicks = true;
	}
}
