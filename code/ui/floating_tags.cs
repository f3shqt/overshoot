using Sandbox.UI;

namespace Overshoot;

internal sealed class FloatingTags<TOwner>( Func<Label> createTag ) where TOwner : Component
{
	readonly Dictionary<TOwner, Label> tags = new();

	public void RemoveDeparted()
	{
		foreach ( var departed in tags.Keys.Where( owner => !owner.IsValid() ).ToArray() )
		{
			tags[departed].Delete( true );
			tags.Remove( departed );
		}
	}

	public Label TagOf( TOwner owner, Panel parent )
	{
		if ( tags.TryGetValue( owner, out var existing ) ) return existing;
		var tag = tags[owner] = createTag();
		parent.AddChild( tag );
		return tag;
	}
}

internal static class FloatingTag
{
	public static void Hide( this Label tag ) => tag.Style.Display = DisplayMode.None;

	public static void ShowAt( this Label tag, Vector2 screenPosition, string text, float opacity )
	{
		tag.Style.Display = DisplayMode.Flex;
		tag.Text = text;
		tag.Style.Left = Length.Fraction( screenPosition.x );
		tag.Style.Top = Length.Fraction( screenPosition.y );
		tag.Style.Opacity = opacity;
	}
}
