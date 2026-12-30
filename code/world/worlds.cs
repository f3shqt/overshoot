namespace Overshoot;

/// <summary>The four preset worlds, in menu order.</summary>
public static class Worlds
{
	internal static readonly WorldLook[] Looks = { Yard.Look, Breakwater.Look, Spillway.Look, Cloudworks.Look };
	public static WorldPreset[] All { get; } = Looks.Select( l => l.Preset ).ToArray();
	public static WorldPreset Find( string key ) => All.FirstOrDefault( w => w.Key == key );
	/// <summary>Paint and framing for a preset. A preset that is not in the list gets plain meadow.</summary>
	internal static WorldLook LookOf( WorldPreset preset ) => Looks.FirstOrDefault( l => l.Preset == preset ) ?? new WorldLook { Preset = preset };
}
