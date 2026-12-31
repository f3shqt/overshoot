namespace Overshoot;

public readonly record struct SceneryItem( string Model, Vector3 Position, float Yaw, float Scale, bool Removable );

public sealed class WorldPreset
{
	public const float KillZClearance = 100;
	const float SpawnSpacing = 60;

	public string Key { get; init; }
	public string Name { get; init; }
	public int Cells { get; init; } = 160;
	public Func<float, float, float> Height { get; init; } = ( x, y ) => 0;
	public Func<float, float, bool> Land { get; init; }
	public Vector3 Spawn { get; init; }
	public float SpawnYaw { get; init; }
	public float KillZ { get; init; } = -300;
	public float Ceiling { get; init; } = 6000;
	public float? Water { get; init; } = -60;
	/// <summary>These parts need negative IDs, like any request. The host numbers them.</summary>
	public Func<Ground, IEnumerable<Piece>> StarterPieces { get; init; } = _ => Array.Empty<Piece>();
	/// <summary>Saved worlds refer to scenery by its place in this list, so only ever append.</summary>
	public Func<Ground, IEnumerable<SceneryItem>> PlaceScenery { get; init; } = _ => Array.Empty<SceneryItem>();
	public IReadOnlyList<SceneryItem> Scenery => scenery ??= PlaceScenery( CreateGround() ).ToArray();

	IReadOnlyList<SceneryItem> scenery;

	public Ground CreateGround() => new( Cells, Height, Land );

	public Vector3 SpawnFor( int slot ) => Spawn + Rotation.FromYaw( SpawnYaw ) * new Vector3( 0, SidestepFor( slot ), 0 );

	static float SidestepFor( int slot ) => slot switch { 1 => SpawnSpacing, 2 => -SpawnSpacing, 3 => 2 * SpawnSpacing, _ => 0 };
}
