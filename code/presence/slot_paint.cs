namespace Overshoot;

public static class SlotPaint
{
	static readonly Color32[] Paints = { new( 255, 183, 54, 255 ), new( 61, 228, 255, 255 ), new( 171, 237, 75, 255 ), new( 255, 106, 153, 255 ) };

	public static Color32 Of( int slot ) => Paints[(slot % Paints.Length + Paints.Length) % Paints.Length];
}
