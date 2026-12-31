namespace Overshoot;

internal sealed class OverheadView : IBuildView
{
	const float ReachFromAbove = 60000;

	public bool Overhead { get; private set; }
	public bool AcceptsClicks { get; set; } = true;
	public Ray CursorRay { get; set; }
	public float Reach => Overhead ? ReachFromAbove : OnFootView.Instance.Reach;

	public Ray Aim( CameraComponent camera ) => Overhead ? CursorRay : OnFootView.Instance.Aim( camera );

	public void Enter()
	{
		Overhead = true;
		AcceptsClicks = false;
	}

	// Clicks count again only once the camera has glided home.
	public void Leave()
	{
		Overhead = false;
		AcceptsClicks = false;
	}
}
