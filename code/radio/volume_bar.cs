using Sandbox.UI;

namespace Overshoot;

/// <summary>The listener's own music volume.</summary>
public sealed class VolumeBar : Panel
{
	const float Loudest = 100;

	public VolumeBar()
	{
		var bar = AddChild<SlideBar>();
		bar.Filled = () => (Radio.Current?.Volume ?? 0) / Loudest;
		bar.Moved = part => Radio.Current?.SetVolume( (int)MathF.Round( part * Loudest ) );
	}
}
