namespace Overshoot;

/// <summary>Where the local player builds from. On foot this is the crosshair. In the overhead editor it is the
/// mouse, from a free camera high above the course. Every building tool reads its ray here and works in both.</summary>
public static class BuildView
{
	/// <summary>The local player is in the overhead editor. Their rider stands still where they left it.</summary>
	public static bool Overhead { get; internal set; }
	/// <summary>Aim ray in world space, set each frame by the overhead camera while Overhead is true.</summary>
	internal static Ray Cursor { get; set; }
	/// <summary>False while the mouse is over a panel or the camera is being dragged. Tools then keep their preview but ignore clicks.</summary>
	public static bool Free { get; internal set; } = true;
	public static float Reach => Overhead ? 60000 : 900;

	public static Ray Aim( CameraComponent camera ) => Overhead ? Cursor : new Ray( camera.WorldPosition, camera.WorldRotation.Forward );

	internal static void Reset()
	{
		Overhead = false;
		Free = true;
	}
}
