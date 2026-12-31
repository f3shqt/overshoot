namespace Overshoot;

public interface IBuildView
{
	bool Overhead { get; }
	bool AcceptsClicks { get; }
	float Reach { get; }
	Ray Aim( CameraComponent camera );
}

public sealed class OnFootView : IBuildView
{
	public static readonly OnFootView Instance = new();
	const float ReachOnFoot = 900;

	public bool Overhead => false;
	public bool AcceptsClicks => true;
	public float Reach => ReachOnFoot;
	public Ray Aim( CameraComponent camera ) => new( camera.WorldPosition, camera.WorldRotation.Forward );
}
