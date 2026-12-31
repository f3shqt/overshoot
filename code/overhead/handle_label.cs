using Sandbox.UI;

namespace Overshoot;

/// <summary>Beside the mouse: what the handle under it does, and the value it is pulled to.</summary>
public sealed class HandleLabel : Panel
{
	const float GapBesidePixels = 28;
	readonly Label tag;

	public HandleLabel()
	{
		tag = AddChild<Label>( "tag" );
	}

	public override void Tick()
	{
		base.Tick();
		var text = Builder.Current?.HandleLabel ?? "";
		tag.Style.Display = text.Length > 0 ? DisplayMode.Flex : DisplayMode.None;
		if ( text.Length == 0 ) return;
		tag.Text = text;
		tag.Style.Left = Length.Fraction( (Mouse.Position.x + GapBesidePixels * Screen.Height / 1080) / Screen.Width );
		tag.Style.Top = Length.Fraction( Mouse.Position.y / Screen.Height );
	}
}
