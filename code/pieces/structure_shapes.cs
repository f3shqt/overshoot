namespace Overshoot;

static class StructureShapes
{
	const float TilePitch = 41.25f, TileSize = 40.25f;

	public static void AddBlock( Shell shell, Vector3 size )
	{
		Steelwork.AddBox( shell, size, new() { BayWidth = 50, BayHeight = 50, FrameWidth = 5, TopRailWidth = 5, Depth = 2, BoltRadius = 1.3f } );
		var deck = new Sheet( Kit.Plate, ConvexPolygon.CentredRectangle( 25, 25 ) );
		foreach ( int x in new[] { -13, -4, 5, 14 } ) deck.PaintRectangle( Kit.Frame, x - 1, -18, x, 18 );
		foreach ( int side in Symmetry.BothSides )
		{
			deck.PaintRectangle( Kit.Gap, side * 21, -18, side * 22, 18 );
			deck.PaintRectangle( Kit.Steel, side * 22, -18, side * 25, 18 );
		}
		new SideRails( SeamStart: 18, LineStart: 19, SteelStart: 22 ).PaintOn( deck, 25, Kit.Marine );
		deck.EmitLevel( shell, size.z );
	}

	public static void AddDeck( Shell shell, Vector3 size )
	{
		Steelwork.AddBox( shell, size, new() { BayWidth = 50, BayHeight = 50, FrameWidth = 5, TopRailWidth = 5, Depth = 2, BoltRadius = 1.2f } );
		var deck = new Sheet( Kit.Steel, ConvexPolygon.CentredRectangle( 100, 100 ) );
		deck.PaintRectangle( Kit.Gap, -95, -95, 95, 95 );
		deck.PaintRectangle( Kit.Marine, -93, -93, 93, 93 );
		deck.PaintRectangle( Kit.Gap, -84, -84, 84, 84 );
		PaintTiles( deck );
		foreach ( var (x, y) in Symmetry.FourCorners )
		{
			deck.PaintRectangle( Kit.Ivory, x * 74, y * 74, x * 56, y * 70 );
			deck.PaintRectangle( Kit.Ivory, x * 74, y * 74, x * 70, y * 56 );
		}
		deck.EmitLevel( shell, size.z );
	}

	static void PaintTiles( Sheet deck )
	{
		var paleTile = Facets.Shade( Kit.Plate, 6 );
		for ( int column = 0; column < 4; column++ )
			for ( int row = 0; row < 4; row++ )
			{
				float x = -82 + column * TilePitch, y = -82 + row * TilePitch;
				deck.PaintRectangle( (column + row) % 2 == 0 ? Kit.Plate : paleTile, x, y, x + TileSize, y + TileSize );
			}
	}
}
