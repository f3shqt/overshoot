namespace Overshoot;

public enum GhostLook { Valid, Invalid, Selected }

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
		ApplyTints();
	}

	public void Place( Vector3 position, Rotation rotation ) => WorldTransform = new Transform( position, rotation );

	public void Show( GhostLook look )
	{
		if ( look == Look ) return;
		Look = look;
		ApplyTints();
	}

	void ApplyTints()
	{
		if ( !glass.IsValid() || !lines.IsValid() ) return;
		glass.Tint = GlassTint( Look );
		lines.Tint = LineTint( Look );
	}

	static Color GlassTint( GhostLook look ) => look switch
	{
		GhostLook.Invalid => new Color( 1, .2f, .1f, .38f ),
		GhostLook.Selected => new Color( 1, .62f, .16f, .32f ),
		_ => new Color( .16f, .85f, .62f, .38f )
	};

	internal static Color LineTint( GhostLook look ) => look switch
	{
		GhostLook.Invalid => new Color( 1, .42f, .28f, .95f ),
		GhostLook.Selected => new Color( 1, .74f, .28f, .95f ),
		_ => new Color( .62f, 1, .87f, .95f )
	};
}
