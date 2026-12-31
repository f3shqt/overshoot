namespace Overshoot;

readonly record struct SideRails( float SeamStart, float LineStart, float SteelStart )
{
	const float PastDeckEdge = 1000;

	public void PaintOn( Sheet deck, float halfLength, Color32 line )
	{
		foreach ( int side in Symmetry.BothSides )
		{
			deck.PaintRectangle( Kit.Gap, -halfLength, side * SeamStart, halfLength, side * LineStart );
			deck.PaintRectangle( line, -halfLength, side * LineStart, halfLength, side * SteelStart );
			deck.PaintRectangle( Kit.Steel, -halfLength, side * SteelStart, halfLength, side * PastDeckEdge );
		}
	}
}
