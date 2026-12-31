namespace Overshoot;

readonly record struct ArrowStyle( float HalfSpan, float Tip, float PaintWidth, float ShadowWidth )
{
	public void PaintOn( Sheet deck, float start, int direction = 1 )
	{
		deck.PaintChevron( Kit.Gap, direction * (start + PaintWidth), direction * ShadowWidth, direction * Tip, HalfSpan );
		deck.PaintChevron( Kit.Ivory, direction * start, direction * PaintWidth, direction * Tip, HalfSpan );
	}
}

sealed record RampStyle( BayLayout Web, float ToeWidth, float SeamWidth, ArrowStyle Arrow, float[] ArrowStarts, SideRails Rails )
{
	public static readonly RampStyle Wedge = new(
		Web: new() { BayWidth = BayLayout.WholeSide, BayHeight = BayLayout.WholeSide, FrameWidth = 4, TopRailWidth = 4.5f, Depth = 2 },
		ToeWidth: 3, SeamWidth: 1,
		Arrow: new( HalfSpan: 18, Tip: 8, PaintWidth: 4, ShadowWidth: 2 ), ArrowStarts: new float[] { -15, 1 },
		Rails: new( SeamStart: 18, LineStart: 19, SteelStart: 22 ) );

	public static readonly RampStyle LongRamp = new(
		Web: new() { BayWidth = BayLayout.WholeSide, BayHeight = BayLayout.WholeSide, FrameWidth = 6, TopRailWidth = 7, Depth = 2, BoltRadius = 1.6f },
		ToeWidth: 4, SeamWidth: 2,
		Arrow: new( HalfSpan: 40, Tip: 16, PaintWidth: 7, ShadowWidth: 3 ), ArrowStarts: new float[] { -56, -24, 8, 40 },
		Rails: new( SeamStart: 40, LineStart: 42, SteelStart: 47 ) );
}

sealed record BankStyle( BayLayout Web, BayLayout Back, float EndSteelWidth, float EndSeamWidth, ArrowStyle Arrow, float[] ArrowStarts, SideRails Rails )
{
	public static readonly BankStyle SmallBank = new(
		Web: new() { BayWidth = BayLayout.WholeSide, BayHeight = BayLayout.WholeSide, FrameWidth = 6, TopRailWidth = 8, Depth = 2, BoltRadius = 1.8f },
		Back: new() { BayWidth = 50, BayHeight = 125, FrameWidth = 5, TopRailWidth = 5, Depth = 2, BoltRadius = 1.4f },
		EndSteelWidth: 2, EndSeamWidth: 1,
		Arrow: new( HalfSpan: 40, Tip: 16, PaintWidth: 7, ShadowWidth: 3 ), ArrowStarts: new float[] { 12, 40, 68 },
		Rails: new( SeamStart: 40, LineStart: 42, SteelStart: 47 ) );

	public static readonly BankStyle SurfBank = new(
		Web: new() { BayWidth = 100, BayHeight = 125, FrameWidth = 9, TopRailWidth = 13, Depth = 3, BoltRadius = 2.4f },
		Back: new() { BayWidth = 100, BayHeight = 125, FrameWidth = 8, TopRailWidth = 8, Depth = 3, BoltRadius = 2.4f },
		EndSteelWidth: 4, EndSeamWidth: 2,
		Arrow: new( HalfSpan: 81, Tip: 28, PaintWidth: 13, ShadowWidth: 5 ), ArrowStarts: new float[] { 14, 58, 102, 146 },
		Rails: new( SeamStart: 81, LineStart: 84, SteelStart: 93 ) );
}

static class SlopeShapes
{
	static readonly BayLayout RampBack = new()
	{
		BayWidth = 50, BayHeight = BayLayout.WholeSide, FrameWidth = 5, TopRailWidth = 5, Depth = 2, BoltRadius = 1.3f
	};
	public static readonly Color32 UpperBankTint = Facets.Shade( Kit.Marine, 15 );

	public static void AddRamp( Shell shell, Vector3 size, RampStyle style )
	{
		Steelwork.AddBelowSlope( shell, size, style.Web, RampBack );
		float x = size.x / 2, y = size.y / 2;
		float toe = x - style.ToeWidth, seam = toe - style.SeamWidth;
		var deck = new Sheet( Kit.Frame, ConvexPolygon.CentredRectangle( x, y ) );
		deck.PaintRectangle( Kit.Steel, -x, -y, -toe, y );
		deck.PaintRectangle( Kit.Gap, -toe, -y, -seam, y );
		foreach ( float start in style.ArrowStarts ) style.Arrow.PaintOn( deck, start );
		deck.PaintRectangle( Kit.Gap, seam, -y, toe, y );
		deck.PaintRectangle( Kit.Steel, toe, -y, x, y );
		style.Rails.PaintOn( deck, x, Kit.Amber );
		float slope = size.z / size.x;
		deck.Emit( shell, p => new Vector3( p.x, p.y, (p.x + x) * slope ) );
	}

	public static void AddBank( Shell shell, Vector3 size, BankStyle style )
	{
		Steelwork.AddBelowSlope( shell, size, style.Web, style.Back );
		float halfClimb = size.x / 2, halfLength = size.y / 2;
		float steel = halfLength - style.EndSteelWidth, seam = steel - style.EndSeamWidth;
		var deck = new Sheet( Kit.Marine, ConvexPolygon.CentredRectangle( halfLength, halfClimb ) );
		deck.PaintRectangle( UpperBankTint, -halfLength, 0, halfLength, halfClimb );
		foreach ( int side in Symmetry.BothSides )
			foreach ( float start in style.ArrowStarts ) style.Arrow.PaintOn( deck, start, side );
		foreach ( int side in Symmetry.BothSides )
		{
			deck.PaintRectangle( Kit.Gap, side * seam, -halfClimb, side * steel, halfClimb );
			deck.PaintRectangle( Kit.Steel, side * steel, -halfClimb, side * halfLength, halfClimb );
		}
		style.Rails.PaintOn( deck, halfLength, Kit.Amber );
		float slope = size.z / size.x;
		// The sheet runs along the ride and up the slope. Mirroring its X keeps the paint facing up.
		deck.Emit( shell, p => new Vector3( p.y, -p.x, (p.y + halfClimb) * slope ) );
	}
}
