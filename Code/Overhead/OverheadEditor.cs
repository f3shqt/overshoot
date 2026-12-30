namespace Overshoot;

/// <summary>Local component beside Builder. Owns the overhead camera and its on-screen bar.</summary>
public sealed class OverheadEditor : Component
{
	public static OverheadEditor Current { get; private set; }
	public string Hint => "";
	public void Enter() { }
	public void Exit() { }
	protected override void OnEnabled() => Current = this;
}
