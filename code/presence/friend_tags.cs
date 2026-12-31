using Sandbox.UI;

namespace Overshoot;

public sealed class FriendTags : PanelComponent
{
	const int BelowHud = 5;
	const float MinVisibleAlpha = .05f;
	readonly FloatingTags<PresenceView> tags = new( CreateTag );

	internal static void Create( GameObject parent )
	{
		var layer = Kit.Child( parent, "Friend names", Vector3.Zero, Rotation.Identity );
		layer.AddComponent<ScreenPanel>().ZIndex = BelowHud;
		layer.AddComponent<FriendTags>();
	}

	protected override void OnUpdate()
	{
		if ( !Panel.IsValid() ) return;
		tags.RemoveDeparted();
		var session = Session.Current;
		var camera = session.IsValid() && session.Playing ? session.Camera : null;
		foreach ( var view in Scene.GetAll<PresenceView>() )
			if ( view.Source.IsValid() && view.Source.Rider.IsValid() ) UpdateTag( tags.TagOf( view, Panel ), view, camera );
	}

	static Label CreateTag()
	{
		var tag = new Label();
		tag.Style.Position = PositionMode.Absolute;
		tag.Style.PointerEvents = PointerEvents.None;
		tag.Style.FontFamily = "Roboto";
		tag.Style.FontSize = 16;
		tag.Style.FontWeight = 700;
		tag.Style.WhiteSpace = WhiteSpace.NoWrap;
		tag.Style.PaddingLeft = tag.Style.PaddingRight = 8;
		tag.Style.PaddingTop = tag.Style.PaddingBottom = 2;
		tag.Style.BackgroundColor = new Color( .047f, .133f, .149f, .88f );
		tag.Style.Set( "border-radius: 4px; transform: translate( -50%, -100% );" );
		return tag;
	}

	static void UpdateTag( Label tag, PresenceView view, CameraComponent camera )
	{
		bool behindCamera = true;
		var screenPosition = camera.IsValid() ? camera.PointToScreenNormal( view.NamePosition, out behindCamera ) : default;
		bool visible = !behindCamera && view.NameAlpha > MinVisibleAlpha;
		if ( !visible )
		{
			tag.Hide();
			return;
		}
		tag.Style.FontColor = view.Source.Colour;
		tag.ShowAt( screenPosition, view.Source.ShortName, Math.Clamp( view.NameAlpha, 0, 1 ) );
	}
}
