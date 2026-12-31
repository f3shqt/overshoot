namespace Overshoot;

/// <summary>A placed zone. Riders never see it. Builders do from overhead, or while they hold one.</summary>
public sealed class ZoneBody : Component
{
	static readonly Color Slab = new( 1, .2f, .12f, .2f ), Stripes = new( 1, .36f, .24f, .4f );
	ModelRenderer slab, stripes;

	public static bool Visible => BuildView.Overhead || Builder.Current?.HoldsZone == true;

	internal void Setup( PieceInfo info )
	{
		slab = PieceArt.GlassBody( GameObject, info );
		stripes = PieceArt.Outline( GameObject, info, true );
		slab.Tint = Slab;
		stripes.Tint = Stripes;
		OnUpdate();
	}

	protected override void OnUpdate() => slab.Enabled = stripes.Enabled = Visible;
}
