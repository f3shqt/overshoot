namespace Overshoot;

internal sealed class GlassPart
{
	const float DarkenedShare = .5f;

	readonly ModelRenderer body, outline;
	public PieceKind Kind { get; }
	public GameObject Root { get; }

	public GlassPart( GameObject parent, PieceKind kind )
	{
		Kind = kind;
		Root = Kit.Child( parent, "Friend preview", Vector3.Zero, Rotation.Identity );
		body = PieceArt.GlassBody( Root, kind );
		outline = PieceArt.Outline( Root, kind, true );
	}

	public void TintAsPreview( Color colour, float bodyAlpha, float outlineAlpha )
	{
		body.Tint = new Color( colour.r * DarkenedShare, colour.g * DarkenedShare, colour.b * DarkenedShare, bodyAlpha );
		outline.Tint = colour.WithAlpha( outlineAlpha );
	}

	public void TintAsFlash( Color colour, float bodyAlpha, float outlineAlpha )
	{
		body.Tint = colour.WithAlpha( bodyAlpha );
		outline.Tint = colour.WithAlpha( outlineAlpha );
	}
}
