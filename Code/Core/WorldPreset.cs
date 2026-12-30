namespace Overshoot;

/// <summary>One preset rock, tree or prop. Its index in the list is its permanent ID, so only ever append.</summary>
public readonly record struct SceneryItem( string Model, Vector3 Position, float Yaw, float Scale, bool Removable );

public sealed class WorldPreset
{
	public string Key { get; init; }
	public string Name { get; init; }
	public string Line { get; init; }
	/// <summary>Ground cells along each side.</summary>
	public int Cells { get; init; } = 160;
	public Func<float, float, float> Height { get; init; } = ( x, y ) => 0;
	/// <summary>Null when the ground has no gaps.</summary>
	public Func<float, float, bool> Land { get; init; }
	/// <summary>Feet position and yaw for player 1. The others stand beside them.</summary>
	public Vector3 Spawn { get; init; }
	public float SpawnYaw { get; init; }
	/// <summary>Falling below this returns the rider at once.</summary>
	public float KillZ { get; init; } = -300;
	public float Ceiling { get; init; } = 6000;
	/// <summary>Sea level, or null for the cloud world.</summary>
	public float? Water { get; init; } = -60;
	/// <summary>Ordinary parts placed in a new world. Use negative IDs. They can be moved, removed and undone like any other.</summary>
	public Func<Ground, IEnumerable<Piece>> Starter { get; init; } = _ => Array.Empty<Piece>();
	public Func<Ground, IEnumerable<SceneryItem>> Plant { get; init; } = _ => Array.Empty<SceneryItem>();
	IReadOnlyList<SceneryItem> scenery;
	public IReadOnlyList<SceneryItem> Scenery => scenery ??= Plant( CreateGround() ).ToArray();

	public Ground CreateGround() => new( Cells, Height, Land );

	public Vector3 SpawnFor( int slot ) => Spawn + Rotation.FromYaw( SpawnYaw ) * new Vector3( 0, slot switch { 1 => 60, 2 => -60, 3 => 120, _ => 0 }, 0 );
}
