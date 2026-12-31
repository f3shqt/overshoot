using Sandbox.UI;

namespace Overshoot;

public sealed class VolumeBar : Panel
{
	readonly Panel fill;

	public VolumeBar()
	{
		AddChild<Panel>( "groove" );
		fill = AddChild<Panel>( "fill" );
	}

	void SetVolumeToMouse()
	{
		float width = Box.Rect.Width;
		bool isLaidOut = width > 1;
		if ( isLaidOut ) Radio.Current?.SetVolume( (int)MathF.Round( MousePosition.x / width * 100 ) );
	}

	protected override void OnMouseDown( MousePanelEvent e )
	{
		base.OnMouseDown( e );
		SetVolumeToMouse();
		e.StopPropagation();
	}

	protected override void OnMouseMove( MousePanelEvent e )
	{
		base.OnMouseMove( e );
		if ( HasActive ) SetVolumeToMouse();
	}

	public override void Tick()
	{
		base.Tick();
		fill.Style.Width = Length.Percent( Radio.Current?.Volume ?? 0 );
	}
}
