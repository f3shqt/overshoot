namespace Overshoot;

/// <summary>Breakwater: a pine island with one long sandy road, a bowl and a cliff jump over a wide beach.</summary>
internal static class Breakwater
{
	const float Water = -60, Half = 230;
	static readonly Vector2 Bowl = new( -1500, 100 );
	/// <summary>Middle of the landing beach. The cliff stands at its east end.</summary>
	static readonly Vector2 Beach = new( -500, 3650 );
	/// <summary>Level clearing inside the loop, kept free for building.</summary>
	static readonly Vector2 Meadow = new( -3700, 250 );
	const float LipX = 1760, LipY = 3600, LipZ = 690;

	/// <summary>The loop: up the east side to the headland, back down through the middle.</summary>
	static readonly Trail Road = new( true, 45,
		new( -5900, -1100, 60 ), new( -4700, -2000, 60 ), new( -2900, -2150, 60 ), new( -900, -1750, 80 ), new( 1100, -2350, 130 ),
		new( 3100, -2100, 250 ), new( 4600, -900, 400 ), new( 5050, 900, 540 ), new( 4500, 2700, 670 ), new( 3000, 2650, 630 ),
		new( 1900, 1400, 470 ), new( 800, 950, 320 ), new( -400, 1250, 180 ), new( -1700, 2150, 60 ), new( -3200, 2700, 20 ), new( -4900, 2200, 35 ), new( -5900, 700, 55 ) );
	/// <summary>Straight on at the top instead of turning back: the cliff.</summary>
	static readonly Trail Spur = new( false, 12, new( 4980, 1300, 575 ), new( 4500, 2700, 675 ), new( 3300, 3500, LipZ ), new( LipX, LipY, LipZ ) );

	static float Coast( float x, float y ) => Shape.Box( x, y, 6950, 6500, 3200 ) + 520 * Shape.Noise( x / 2500, y / 2500, 31 )
		+ 150 * Shape.Noise( x / 850, y / 850, 32 ) + 3000 * Shape.Hill( x - Beach.x, y - 6400, 3600, 2500 );

	static float Height( float x, float y )
	{
		float d = Coast( x, y );
		float inland = Shape.Ease( -500, -2300, d );
		float h = 20 + inland * (60 + 110 * Shape.Noise( x / 1500, y / 1500, 33 ) + 40 * Shape.Noise( x / 620, y / 620, 34 ));
		h += 640 * Shape.Hill( x - 700, y + 4700, 2600, 1300 ) + 520 * Shape.Hill( x + 3900, y + 4300, 1500, 1300 ) + 560 * Shape.Hill( x - 2900, y + 200, 1500, 1500 );
		// The headland is sheer towards the beach and the sea, gentle on the road side.
		float mesa = Shape.Box( x - 3130, y - 3560, 1500, 900, 380 );
		float sheer = MathF.Max( Shape.Ease( 2300, 1700, x ), Shape.Ease( 3900, 4400, y ) );
		h = Shape.Mix( LipZ, h, Shape.Ease( 0, Shape.Mix( 1500, 190, sheer ), mesa ) );
		// The beach: level, wide and empty.
		float sand = Shape.Box( x - Beach.x, y - Beach.y, 2150, 900, 500 );
		if ( x < LipX - 40 ) h = Shape.Mix( 6 - 22 * Shape.Ease( 3600, 4600, y ), h, Shape.Ease( 0, 620, sand ) );
		float bowl = Shape.Length( x - Bowl.x, y - Bowl.y );
		h = Shape.Mix( h, 105, Shape.Ease( 1750, 1100, bowl ) );
		if ( bowl < 1050 ) h -= 150 * Shape.Ease( 960, 260, bowl ) - 26 * Shape.Ease( 1050, 960, bowl ) * Shape.Ease( 700, 900, bowl );
		h = Shape.Mix( 70, h, Shape.Ease( 0, 420, Shape.Box( x - Meadow.x, y - Meadow.y, 1020, 1020, 250 ) ) );
		h = Shape.Shore( d, h, Water, 380 );
		if ( d > -200 ) return h;
		h = Road.Grade( h, x, y, Half + 60, 520 );
		h = Spur.Grade( h, x, y, Half + 60, 420 );
		// The spur ends at the lip. Keep its shoulder from spilling over the edge.
		if ( x < LipX - 40 && y > 2700 ) h = MathF.Min( h, Shape.Mix( LipZ, 6, Shape.Ease( LipX - 40, LipX - 240, x ) ) );
		return h;
	}

	static float OnRoad( Vector3 p )
	{
		float road = Road.Nearest( p.x, p.y ).Distance - Half, spur = p.x > LipX - 60 ? Spur.Nearest( p.x, p.y ).Distance - Half : 1000;
		return MathF.Min( road, spur ) + 14 * Shape.Noise( p.x / 240, p.y / 240, 36 );
	}

	static float OnSand( Vector3 p )
	{
		float shore = p.z + 14 - 20 * Shape.Noise( p.x / 380, p.y / 380, 37 );
		float beach = Shape.Box( p.x - Beach.x, p.y - Beach.y - 150, 2230, 1100, 600 ) + 90 * Shape.Noise( p.x / 420, p.y / 420, 38 );
		return MathF.Min( shore, p.z < 60 ? beach : 1000 );
	}

	static (Vector3 Point, float Yaw) Spawn => Road.At( 1720 );

	static IEnumerable<Piece> Starter( Ground ground )
	{
		var kit = new Parts( ground );
		void Along( Trail trail, float at, int strips, float side = 0 )
		{
			for ( int i = 0; i < strips; i++ )
			{
				var (p, yaw) = trail.At( at + i * 106 );
				p += Rotation.FromYaw( yaw ).Left * side;
				kit.Lay( PieceKind.BoostStrip, p.x, p.y, yaw );
			}
		}
		var (start, heading) = Spawn;
		var turn = Rotation.FromYaw( heading );
		var bay = start + turn * new Vector3( 60, -170, 0 );
		kit.Lay( PieceKind.Buggy, bay.x, bay.y, heading );
		var tune = start + turn * new Vector3( 170, 175, 0 );
		kit.Lay( PieceKind.Boombox, tune.x, tune.y, heading + 215 );

		Along( Road, 2250, 2 );
		// One strip at the start of each straight. A bend never follows closer than a second behind.
		foreach ( float at in new[] { 5900f, 15900, 20800 } ) Along( Road, at, 1 );
		// Run-up and launch at the cliff.
		Along( Spur, Spur.Length - 900, 3 );
		foreach ( int side in new[] { -60, 0, 60 } ) kit.Lay( PieceKind.LaunchPad, LipX + 90, LipY + side, 180 );

		// Kickers across the bowl.
		foreach ( int s in new[] { -1, 1 } )
		{
			kit.Lay( PieceKind.JumpPad, Bowl.x + s * 860, Bowl.y, s > 0 ? 180 : 0 );
			kit.Lay( PieceKind.BoostStrip, Bowl.x, Bowl.y + s * 420, s > 0 ? -90 : 90 );
		}
		// Two banks on the beach to catch and turn a long landing.
		foreach ( int i in new[] { 0, 1 } ) kit.Add( PieceKind.SurfBank, new( -2300 - i * 400, 4200, ground.HeightAt( -2300 - i * 400, 4200 ) - 6 ), 90 );
		return kit.List;
	}

	static Route[] Routes( Ground ground )
	{
		Vector3[] Walk( Trail t, float from, float to )
		{
			var list = new List<Vector3>();
			for ( float d = from; d < to; d += 150 ) list.Add( t.At( d ).Point );
			list.Add( t.At( to ).Point );
			return list.ToArray();
		}
		var cliff = Walk( Spur, 1700, Spur.Length ).Append( new Vector3( -2300, LipY + 40, 0 ) ).ToArray();
		return new[] { new Route( "Cliff jump", cliff ), new Route( "Loop", Walk( Road, 1720, Road.Length ) ) };
	}

	static IEnumerable<SceneryItem> Plant( Ground ground )
	{
		bool Open( float x, float y ) =>
			Shape.Box( x - Beach.x, y - Beach.y, 2250, 900, 300 ) < 0 || Shape.Length( x - Bowl.x, y - Bowl.y ) < 1120 ||
			Shape.Box( x - Meadow.x, y - Meadow.y, 1000, 1000, 200 ) < 0 || x is > 1200 and < 2300 && MathF.Abs( y - LipY ) < 700;
		var grove = new Planter( Look, ground, 5203, Open );
		grove.Plant( "harbor_beacon", 3900, 4120, 1, 200, 230, true );
		for ( int i = 0; i < 160 && grove.List.Count < 610; i++ )
		{
			float x = grove.Dice.Range( -6600, 6600 ), y = grove.Dice.Range( -6300, 6300 ), d = Coast( x, y );
			if ( d > -260 ) continue;
			bool rocks = ground.HeightAt( x, y ) > 430 ? grove.Dice.Pick( 2 ) == 0 : grove.Dice.Pick( 6 ) == 0;
			grove.Stand( x, y, 400, 4 + grove.Dice.Pick( 5 ), rocks, 3, 290 );
		}
		// Rocks at the foot of the cliff, clear of the flight line.
		foreach ( var (x, y) in new[] { (1480f, 2750f), (1420, 2600), (1540, 4420), (1400, 4480), (1330, 2690) } ) grove.Plant( "slate_outcrop", x, y, 1.4f, null, 600 );
		grove.Float( "coastal_freighter", -2600, 9200, 24 );
		foreach ( var (x, y) in new[] { (-3100f, 5900f), (-1500, 5750), (300, 5800), (2000, 6100) } ) grove.Float( "bell_buoy", x, y, x );
		return grove.List;
	}

	public static WorldLook Look { get; } = new()
	{
		Preset = new()
		{
			Key = "breakwater", Name = "Breakwater", Line = "Long roads, one big cliff", Cells = 160, Height = Height, Water = Water, KillZ = -300,
			Spawn = Spawn.Point + Vector3.Up, SpawnYaw = Spawn.Yaw, Starter = Starter, Plant = Plant
		},
		Coats = new Coat[]
		{
			new( OnRoad, ( p, n ) => Paint.Clay ),
			new( OnSand, ( p, n ) => p.z < Water + 14 ? Paint.Damp : Paint.Sand )
		},
		Routes = Routes, Islands = .42f,
		Menu = new( new( 1500, 3500, 420 ), 3300, 760, 128, 62 ),
		Overview = new( new( 0, 300, 100 ), 10200, 4700, 118, 60 ),
		Sky = new() { Horizon = new( 228, 182, 146, 255 ), Low = new( 124, 178, 196, 255 ), Sun = Rotation.From( 38, -58, 0 ) }
	};
}
