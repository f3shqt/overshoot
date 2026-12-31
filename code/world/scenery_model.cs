namespace Overshoot;

internal static class SceneryModel
{
	public const string TallPine = "tall_pine", ShorePine = "shore_pine";
	public const string SlateOutcrop = "slate_outcrop", SlateStones = "slate_stones";
	public const string FlowerShrub = "flower_shrub", GoldGrass = "gold_grass";
	public const string HarborBeacon = "harbor_beacon", WorkLamp = "work_lamp";
	public const string BellBuoy = "bell_buoy", CoastalFreighter = "coastal_freighter";

	public static bool IsTree( string model ) => model is TallPine or ShorePine;
	public static bool IsRock( string model ) => model is SlateOutcrop or SlateStones;
	public static bool IsAfloat( string model ) => model is BellBuoy or CoastalFreighter;

	public static float RadiusOf( string model ) => model switch
	{
		TallPine => 62, ShorePine => 47, SlateOutcrop => 68, SlateStones => 41, FlowerShrub => 30,
		GoldGrass => 18, HarborBeacon => 95, WorkLamp => 20, _ => 40
	};
}
