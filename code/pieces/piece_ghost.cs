namespace Overshoot;

public enum GhostLook { Valid, Invalid, Selected }

/// <summary>A preview made by <see cref="PieceArt.Ghost"/>. Moving it only sets a transform, and a repeated look costs nothing.</summary>
public sealed class PieceGhost : Component
{
	public PieceKind Kind { get; private set; }
	public GhostLook Look { get; private set; }
	ModelRenderer glass, lines;

	internal void Setup( PieceKind kind )
	{
		Kind = kind;
		glass = PieceArt.GlassBody( GameObject, kind );
		lines = PieceArt.Outline( GameObject, kind, true );
		Tint();
	}

	/// <summary>World pose, the same as <see cref="Piece.Pose"/>.</summary>
	public void Place( Vector3 position, Rotation rotation ) => WorldTransform = new Transform( position, rotation );

	public void Show( GhostLook look )
	{
		if ( look == Look ) return;
		Look = look;
		Tint();
	}

	void Tint()
	{
		if ( !glass.IsValid() || !lines.IsValid() ) return;
		glass.Tint = Look switch
		{
			GhostLook.Invalid => new Color( 1, .2f, .1f, .38f ),
			GhostLook.Selected => new Color( 1, .62f, .16f, .32f ),
			_ => new Color( .16f, .85f, .62f, .38f )
		};
		lines.Tint = Lines( Look );
	}

	internal static Color Lines( GhostLook look ) => look switch
	{
		GhostLook.Invalid => new Color( 1, .42f, .28f, .95f ),
		GhostLook.Selected => new Color( 1, .74f, .28f, .95f ),
		_ => new Color( .62f, 1, .87f, .95f )
	};
}
