namespace Overshoot;

internal delegate Color32 GroundTint( Vector3 position, Vector3 normal );

internal sealed record Coat( Func<Vector3, float> SignedDistance, GroundTint Tint )
{
	public const float FarOutside = 1000;
}

internal readonly record struct Marking( Vector2 Centre, Vector2 Half, float Yaw, Color32 Tint )
{
	public static IEnumerable<Marking> StartLine( float x, float y )
	{
		for ( int i = -3; i <= 3; i++ ) yield return new( new( x, y + i * 60 ), new( 60, 14 ), 0, Paint.Ivory );
	}
}

internal readonly record struct Shot( Vector3 Target, float Distance, float Height, float Yaw, float FieldOfView )
{
	public (Vector3 Position, Rotation Rotation) CameraPose( float swingYaw )
	{
		var position = Target + Rotation.FromYaw( Yaw + swingYaw ).Forward * Distance + Vector3.Up * Height;
		return (position, Rotation.LookAt( (Target - position).Normal ));
	}
}

internal sealed record Route( string Name, Vector3[] FeetPositions, bool IsSurf = false );

internal sealed class WorldLook
{
	public WorldPreset Preset { get; init; }
	public GroundTint Ground { get; init; } = Paint.Meadow;
	public Coat[] CoatsFromTopDown { get; init; } = Array.Empty<Coat>();
	public Marking[] Markings { get; init; } = Array.Empty<Marking>();
	public Func<Ground, Route[]> Routes { get; init; } = _ => Array.Empty<Route>();
	public Shot Menu { get; init; } = new( Vector3.Up * 100, 3000, 900, -140, 65 );
	public bool IsAboveClouds => Preset?.Water == null;
	public SkyLook Sky { get; init; } = new();
	public float DistantIslandChance { get; init; } = .3f;
	public Color32 Cliff { get; init; } = new( 92, 116, 130, 255 );
	public Color32 Lip { get; init; } = new( 98, 148, 98, 255 );
}

internal sealed class SkyLook
{
	public Color32 Horizon { get; init; } = new( 226, 186, 150, 255 );
	public Color32 Low { get; init; } = new( 122, 180, 202, 255 );
	public Color32 Mid { get; init; } = new( 78, 152, 196, 255 );
	public Color32 High { get; init; } = new( 46, 110, 170, 255 );
	public Rotation SunlightDirection { get; init; } = Rotation.From( 42, -52, 0 );
	// Sunlight, sky light and ambient add up to about 1.4 on level ground, so ground paint above 215 clips to white.
	public Color Sunlight { get; init; } = new Color( 1, .84f, .64f ) * 1.45f;
	public Color SkyLight { get; init; } = new( .16f, .23f, .30f );
	public Color Ambient { get; init; } = new( .28f, .34f, .40f );
	public Color Haze { get; init; } = new( .41f, .61f, .73f );
}
