using Sandbox.UI;

namespace Overshoot;

/// <summary>Click or drag anywhere along it.</summary>
public sealed class SlideBar : Panel
{
	/// <summary>How much of the bar is filled, from none to 1.</summary>
	public Func<float> Filled { get; set; }
	public Action<float> Moved { get; set; }
	public Action LetGo { get; set; }
	readonly Panel fill, thumb;

	public SlideBar()
	{
		AddChild<Panel>( "groove" );
		fill = AddChild<Panel>( "fill" );
		thumb = AddChild<Panel>( "thumb" );
	}

	void Follow()
	{
		float width = Box.Rect.Width;
		if ( width > 1 ) Moved?.Invoke( Math.Clamp( MousePosition.x / width, 0, 1 ) );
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

	protected override void OnMouseUp( MousePanelEvent e )
	{
		base.OnMouseUp( e );
		LetGo?.Invoke();
		e.StopPropagation();
	}

	public override void Tick()
	{
		base.Tick();
		fill.Style.Width = thumb.Style.Left = Length.Fraction( Filled?.Invoke() ?? 0 );
	}
}
