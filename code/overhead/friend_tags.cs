using Sandbox.UI;

namespace Overshoot;

/// <summary>Names beside what friends look at. Its own layer under the HUD, because it is needed on foot and overhead.
/// Only positions change per frame, and nothing in it takes the mouse.</summary>
public sealed class FriendTags : PanelComponent
{
	readonly Dictionary<PresenceView, Label> tags = new();

	/// <summary>Made by the overhead editor, once.</summary>
	internal static void Create( GameObject parent )
	{
		var go = Kit.Child( parent, "Friend names", Vector3.Zero, Rotation.Identity );
		go.AddComponent<ScreenPanel>().ZIndex = 5;
		go.AddComponent<FriendTags>();
	}

	protected override void OnUpdate()
	{
		if ( !Panel.IsValid() ) return;
		var session = Session.Current;
		var camera = session.IsValid() && session.Playing ? session.Camera : null;
		foreach ( var gone in tags.Keys.Where( v => !v.IsValid() ).ToArray() )
		{
			tags[gone].Delete( true );
			tags.Remove( gone );
		}
		foreach ( var view in Scene.GetAll<PresenceView>() )
		{
			if ( !view.Source.IsValid() || !view.Source.Rider.IsValid() ) continue;
			if ( !tags.TryGetValue( view, out var tag ) )
			{
				tags[view] = tag = new Label();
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
				Panel.AddChild( tag );
			}
			bool behind = true;
			var at = camera.IsValid() ? camera.PointToScreenNormal( view.NameAt, out behind ) : default;
			bool show = !behind && view.NameAlpha > .05f;
			tag.Style.Display = show ? DisplayMode.Flex : DisplayMode.None;
			if ( !show ) continue;
			var name = view.Source.Rider.DisplayName;
			tag.Text = name.Length > 24 ? name[..24] : name;
			tag.Style.FontColor = view.Source.Colour;
			tag.Style.Left = Length.Fraction( at.x );
			tag.Style.Top = Length.Fraction( at.y );
			tag.Style.Opacity = Math.Clamp( view.NameAlpha, 0, 1 );
		}
	}
}
