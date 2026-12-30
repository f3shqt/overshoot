namespace Overshoot;

/// <summary>Draws the edge of one flag zone: a bright line on the floor under a faint wall as high as the zone.</summary>
internal sealed class ZoneMark
{
	const int RingSides = 48;
	const float LineHalf = 2, TopLine = 3, Clearance = 1.2f;
	readonly Sketch line, wall;
	FlagZone drawn;
	Vector3[] path = Array.Empty<Vector3>();
	Color tint;

	public ZoneMark( GameObject parent )
	{
		line = Sketch.On( parent, "Zone line" );
		wall = Sketch.On( parent, "Zone wall" );
	}

	public bool IsValid => line.IsValid();

	public static Color ColourOf( PieceKind kind, bool reached ) => kind switch
	{
		PieceKind.CheckpointFlag when !reached => Kit.Lamp,
		PieceKind.FinishFlag => Kit.Ivory,
		_ => Kit.Mint
	};

	public void Show( FlagZone zone, Ground ground, bool reached )
	{
		var next = zone.Gate ? new[] { zone.From, zone.To } : Ring( zone, ground );
		var colour = ColourOf( zone.Kind, reached );
		if ( zone == drawn && colour == tint && next.AsSpan().SequenceEqual( path ) ) return;
		drawn = zone;
		tint = colour;
		path = next;
		line.Begin();
		wall.Begin();
		for ( int i = 0; i + 1 < path.Length; i++ )
		{
			Vector3 a = path[i] + Vector3.Up * Clearance, b = path[i + 1] + Vector3.Up * Clearance;
			line.Line( a, b, zone.Gate ? FlagZone.GateRadius : LineHalf );
			wall.Wall( a, b, 0, FlagZone.Height );
			if ( zone.Gate ) line.Wall( a, b, FlagZone.Height - TopLine, FlagZone.Height );
		}
		line.End( tint.WithAlpha( .85f ) );
		wall.End( tint.WithAlpha( zone.Gate ? .16f : .07f ) );
	}

	/// <summary>Follows the ground, so a slope never swallows half of it.</summary>
	static Vector3[] Ring( FlagZone zone, Ground ground )
	{
		return Enumerable.Range( 0, RingSides + 1 ).Select( i =>
		{
			var p = zone.From + Rotation.FromYaw( i * 360f / RingSides ).Forward * FlagZone.RingRadius;
			return ground.Solid( p ) ? p.WithZ( MathF.Max( p.z, MathF.Min( ground.HeightAt( p ), p.z + FlagZone.Height ) ) ) : p;
		} ).ToArray();
	}

	public void Hide()
	{
		line.Hide();
		wall.Hide();
		drawn = default;
	}
}

/// <summary>As many marks as there are zones to show, reused from one drawing to the next.</summary>
internal sealed class ZoneMarks( Func<GameObject> parent )
{
	readonly List<ZoneMark> marks = new();

	public void Show( IReadOnlyList<FlagZone> zones, Ground ground, Func<int, bool> reached )
	{
		marks.RemoveAll( m => !m.IsValid );
		while ( marks.Count < zones.Count ) marks.Add( new( parent() ) );
		for ( int i = 0; i < marks.Count; i++ )
			if ( i < zones.Count ) marks[i].Show( zones[i], ground, reached( zones[i].Id ) );
			else marks[i].Hide();
	}

	public void Hide()
	{
		foreach ( var mark in marks ) mark.Hide();
	}
}
