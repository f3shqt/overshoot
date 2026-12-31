namespace Overshoot;

internal static class Easing
{
	public static float SmoothStep( float share )
	{
		share = Math.Clamp( share, 0, 1 );
		return share * share * (3 - 2 * share);
	}

	public static float SmoothStep( float from, float to, float value ) => SmoothStep( (value - from) / (to - from) );

	public static float ShareCovered( float ratePerSecond, float seconds ) => 1 - MathF.Exp( -ratePerSecond * seconds );

	public static float Mix( float from, float to, float share ) => from + (to - from) * share;
}
