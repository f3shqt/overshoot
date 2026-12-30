using Sandbox.UI;

namespace Overshoot;

/// <summary>Click or drag anywhere along it.</summary>
public sealed class VolumeBar : Panel
{
	readonly Panel fill, thumb;

	public VolumeBar()
	{
		AddChild<Panel>( "groove" );
		fill = AddChild<Panel>( "fill" );
		thumb = AddChild<Panel>( "thumb" );
	}

	void Follow()
	{
		float width = Box.Rect.Width;
		if ( width > 1 ) Radio.Current?.SetVolume( (int)MathF.Round( MousePosition.x / width * 100 ) );
	}

	protected override void OnMouseDown( MousePanelEvent e )
	{
		base.OnMouseDown( e );
		Follow();
		e.StopPropagation();
	}

	protected override void OnMouseMove( MousePanelEvent e )
	{
		base.OnMouseMove( e );
		if ( HasActive ) Follow();
	}

	public override void Tick()
	{
		base.Tick();
		fill.Style.Width = thumb.Style.Left = Length.Percent( Radio.Current?.Volume ?? 0 );
	}
}
