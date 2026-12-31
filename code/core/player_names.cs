namespace Overshoot;

public static class PlayerNames
{
	const int MaxShownLength = 24;

	public static string Shorten( string name ) => name.Length > MaxShownLength ? name[..MaxShownLength] : name;
}
