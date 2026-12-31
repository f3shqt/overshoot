namespace Overshoot;

public static class Worlds
{
	internal static readonly WorldLook[] Looks = { Yard.Look, Breakwater.Look, Spillway.Look, Cloudworks.Look };
	public static WorldPreset[] All { get; } = Looks.Select( look => look.Preset ).ToArray();

	public static WorldPreset Find( string key ) => All.FirstOrDefault( preset => preset.Key == key );

	internal static WorldLook LookOf( WorldPreset preset ) =>
		Looks.FirstOrDefault( look => look.Preset == preset ) ?? new WorldLook { Preset = preset };
}
