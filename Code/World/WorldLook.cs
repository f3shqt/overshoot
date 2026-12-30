namespace Overshoot;

/// <summary>A painted area on the ground: roads, paving, sand. Inside is negative.</summary>
internal sealed record Coat( Func<Vector3, float> Inside, Func<Vector3, Vector3, Color32> Tint );

/// <summary>A flat stripe or marking drawn on the ground.</summary>
internal readonly record struct Marking( Vector2 Centre, Vector2 Half, float Yaw, Color32 Tint );

/// <summary>A camera framing for the menu background, the world card and the previews.</summary>
internal readonly record struct Shot( Vector3 Target, float Distance, float Height, float Yaw, float Fov );

/// <summary>A tested way to ride the starter parts: feet positions to steer through, in order.</summary>
internal sealed record Route( string Name, Vector3[] Points, bool Surf = false );

/// <summary>Everything about a preset that is not shared state: paint, sky, framing and the tested routes.</summary>
internal sealed class WorldLook
{
	public WorldPreset Preset { get; init; }
	/// <summary>Base ground colour from the middle of a triangle and its normal.</summary>
	public Func<Vector3, Vector3, Color32> Ground { get; init; } = Paint.Meadow;
	/// <summary>Painted in order. The first coat that covers a spot wins.</summary>
	public Coat[] Coats { get; init; } = Array.Empty<Coat>();
	public Marking[] Markings { get; init; } = Array.Empty<Marking>();
	public Func<Ground, Route[]> Routes { get; init; } = _ => Array.Empty<Route>();
	public Shot Menu { get; init; } = new( Vector3.Up * 100, 3000, 900, -140, 65 );
	public Shot Overview { get; init; } = new( Vector3.Zero, 11000, 6500, -140, 55 );
	public bool Clouds => Preset?.Water == null;
	public SkyLook Sky { get; init; } = new();
	/// <summary>Chance of a distant island on each bearing. The Yard keeps an open horizon.</summary>
	public float Islands { get; init; } = .3f;
	public Color32 Cliff { get; init; } = new( 92, 116, 130, 255 );
	public Color32 Lip { get; init; } = new( 98, 148, 98, 255 );
}

internal sealed class SkyLook
{
	public Color32 Horizon { get; init; } = new( 226, 186, 150, 255 );
	public Color32 Low { get; init; } = new( 122, 180, 202, 255 );
	public Color32 Mid { get; init; } = new( 78, 152, 196, 255 );
	public Color32 High { get; init; } = new( 46, 110, 170, 255 );
	/// <summary>Where the sunlight points.</summary>
	public Rotation Sun { get; init; } = Rotation.From( 42, -52, 0 );
	/// <summary>Sun, sky and ambient add up to about 1.4 on level ground. Paint has to stay under 215 or it clips to white.</summary>
	public Color Light { get; init; } = new Color( 1, .84f, .64f ) * 1.45f;
	public Color Fill { get; init; } = new( .16f, .23f, .30f );
	public Color Ambient { get; init; } = new( .28f, .34f, .40f );
	public Color Haze { get; init; } = new( .41f, .61f, .73f );
}

/// <summary>Shared ground palette. sRGB, read back as linear by the island shader.</summary>
internal static class Paint
{
	public static readonly Vector3 Turf = new( 98, 152, 100 ), Fern = new( 78, 134, 98 ), Meadow_ = new( 126, 168, 98 ),
		Dry = new( 160, 172, 92 ), Slate = new( 112, 130, 142 ), Deep = new( 82, 102, 116 );
	public static readonly Color32 Sand = new( 186, 152, 101, 255 ), Damp = new( 164, 134, 94, 255 ), Clay = new( 184, 134, 82, 255 ),
		Paving = new( 126, 134, 132, 255 ), Ivory = new( 208, 197, 167, 255 );

	public static Color32 Of( Vector3 v ) => new( (byte)Math.Clamp( v.x, 0, 255 ), (byte)Math.Clamp( v.y, 0, 255 ), (byte)Math.Clamp( v.z, 0, 255 ), 255 );

	/// <summary>Grass that dries out on slopes and breaks into slate where it is steep.</summary>
	public static Color32 Meadow( Vector3 p, Vector3 n )
	{
		float field = Shape.Noise( p.x / 900, p.y / 900, 411 ) * .7f + Shape.Noise( p.x / 260, p.y / 260, 57 ) * .5f;
		var tint = field < 0 ? Vector3.Lerp( Turf, Fern, MathF.Min( 1, -field * 1.3f ) ) : Vector3.Lerp( Turf, Meadow_, MathF.Min( 1, field * 1.3f ) );
		tint = Vector3.Lerp( tint, Dry, Shape.Ease( .992f, .93f, n.z ) * .85f );
		float rough = n.z + field * .03f;
		if ( rough < .84f ) tint = Vector3.Lerp( Slate, Deep, Shape.Ease( .8f, .45f, n.z ) );
		return Of( tint );
	}

	/// <summary>Paving with a joint every few cells, so speed and distance are easy to read.</summary>
	public static Color32 Slabs( Vector3 p, Color32 tint, int size = 400 )
	{
		int i = (int)MathF.Floor( p.x / size ), j = (int)MathF.Floor( p.y / size );
		return Facets.Shade( tint, (int)(Shape.Roll( i, j, 88 ) * 14) - 7 + ((i + j) % 2 == 0 ? 3 : -3) );
	}
}
