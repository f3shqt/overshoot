using Sandbox.UI;

namespace Overshoot;

public sealed class FriendTags : PanelComponent
{
	const int BelowHud = 5;
	const float MinVisibleAlpha = .05f;
	readonly Dictionary<PresenceView, Label> tags = new();

	internal static void Create( GameObject parent )
	{
		var layer = Kit.Child( parent, "Friend names", Vector3.Zero, Rotation.Identity );
		layer.AddComponent<ScreenPanel>().ZIndex = BelowHud;
		layer.AddComponent<FriendTags>();
	}

	protected override void OnUpdate()
	{
		if ( !Panel.IsValid() ) return;
		RemoveTagsOfLeavers();
		var session = Session.Current;
		var camera = session.IsValid() && session.Playing ? session.Camera : null;
		foreach ( var view in Scene.GetAll<PresenceView>() )
			if ( view.Source.IsValid() && view.Source.Rider.IsValid() ) UpdateTag( TagOf( view ), view, camera );
	}

	void RemoveTagsOfLeavers()
	{
		foreach ( var leaver in tags.Keys.Where( view => !view.IsValid() ).ToArray() )
		{
			tags[leaver].Delete( true );
			tags.Remove( leaver );
		}
	}

	Label TagOf( PresenceView view )
	{
		if ( !tags.TryGetValue( view, out var tag ) )
		{
			tags[view] = tag = CreateTag();
			Panel.AddChild( tag );
		}
		return tag;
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
		tag.Style.Display = visible ? DisplayMode.Flex : DisplayMode.None;
		if ( !visible ) return;
		tag.Text = view.Source.ShortName;
		tag.Style.FontColor = view.Source.Colour;
		tag.Style.Left = Length.Fraction( screenPosition.x );
		tag.Style.Top = Length.Fraction( screenPosition.y );
		tag.Style.Opacity = Math.Clamp( view.NameAlpha, 0, 1 );
	}
}
