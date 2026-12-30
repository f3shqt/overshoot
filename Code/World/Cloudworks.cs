namespace Overshoot;

/// <summary>Cloudworks: turf-topped slate islands over a sea of cloud. Jump pads climb, long launches come home.</summary>
internal static class Cloudworks
{
	/// <summary>A fall is over in about a second.</summary>
	public const float Kill = 130;

	readonly record struct Isle( float X, float Y, float RadiusX, float RadiusY, float Z, float Ragged = 1 );

	static readonly Isle Home = new( -3900, -700, 2350, 2250, 500 ), First = new( -350, -700, 950, 560, 600 ), Second = new( 1800, -700, 950, 700, 700 ),
		Third = new( 1950, 1700, 640, 1430, 800 ), Drop = new( -780, 1790, 1520, 760, 700 );
	static readonly Isle[] Isles =
	{
		Home, First, Second, Third, Drop,
		new( -500, -4100, 1750, 1500, 500 ), new( 4700, -2700, 1500, 1700, 640 ), new( 4900, 4300, 1400, 1300, 980 ), new( -4200, 4600, 1500, 1250, 620 ),
		new( 1100, 5100, 900, 700, 860 ), new( 3900, 900, 420, 480, 760 ), new( -2100, 3900, 330, 300, 560 ), new( 2300, -4300, 420, 380, 560 ), new( -6500, 2700, 450, 380, 700 )
	};

	/// <summary>Distance outside an island, roughly in inches.</summary>
	static float Beyond( Isle i, float x, float y )
	{
		float dx = x - i.X, dy = y - i.Y, r = Shape.Length( dx / i.RadiusX, dy / i.RadiusY );
		float wobble = 90 * Shape.Noise( x / 420, y / 420, 51 ) + 50 * Shape.Noise( x / 230, y / 230, 52 );
		return (r - 1) * MathF.Min( i.RadiusX, i.RadiusY ) + wobble * i.Ragged * (i.RadiusX > 1200 ? 1.4f : .7f);
	}

	static (Isle Isle, float Beyond) Nearest( float x, float y )
	{
		var best = (Isles[0], float.MaxValue);
		foreach ( var i in Isles )
		{
			float d = Beyond( i, x, y );
			if ( d < best.Item2 ) best = (i, d);
		}
		return best;
	}

	static bool Land( float x, float y ) => Nearest( x, y ).Beyond < 0;

	static float Height( float x, float y )
	{
		var (isle, d) = Nearest( x, y );
		// Level in the middle, with a low broken rim that never stands in a take-off.
		float rim = Shape.Ease( -330, -120, d ) * MathF.Max( 0, Shape.Noise( x / 300, y / 300, 53 ) ) * 46;
		bool lane = MathF.Abs( y + 700 ) < 420 && x is > -3200 and < 2900 || MathF.Abs( x - 1950 ) < 420 && y is > -1500 and < 3200 || isle == Drop;
		return isle.Z + (lane ? 0 : rim);
	}

	/// <summary>How far a wide row of pads can go along a ray before one of them hangs over the edge.</summary>
	static Vector3 Rim( Ground g, float x, float y, float yaw )
	{
		var turn = Rotation.FromYaw( yaw );
		var step = turn.Forward * 10;
		var p = new Vector3( x, y, 0 );
		while ( g.Solid( p + step ) && g.Solid( p + step + turn.Left * 90 ) && g.Solid( p + step - turn.Left * 90 ) ) p += step;
		return p.WithZ( g.HeightAt( p ) );
	}

	const float Homeward = -150;

	static IEnumerable<Piece> Starter( Ground ground )
	{
		var kit = new Parts( ground );
		kit.Lay( PieceKind.Buggy, -3140, -930, 0 );
		kit.Lay( PieceKind.Boombox, -3050, -510, 215 );

		// Up: a row of jump pads at the edge of each island. A walking start clears every one of these.
		void Hop( float x, float y, float yaw, int strips )
		{
			var turn = Rotation.FromYaw( yaw );
			var edge = Rim( ground, x, y, yaw ) - turn.Forward * 50;
			foreach ( int side in new[] { -60, 0, 60 } )
			{
				var p = edge + turn.Left * side;
				kit.Lay( PieceKind.JumpPad, p.x, p.y, yaw );
			}
			var run = edge - turn.Forward * (30 + 50 + 100 * (strips - 1));
			kit.Strips( run.x, run.y, yaw, strips );
		}
		Hop( -2400, -700, 0, 2 );
		Hop( -100, -700, 0, 1 );
		Hop( 1950, -500, 90, 1 );

		// Straight up on the third island: a pad below, a deck above, and the long drop off its side.
		foreach ( int side in new[] { -60, 0, 60 } ) kit.Lay( PieceKind.JumpPad, 1950 + side, 1100, 90 );
		var decks = kit.Platform( 1550, 1250, 3, 4, 800, 975 );
		for ( int j = 1; j < 4; j++ )
			foreach ( int side in new[] { -60, 0, 60 } ) kit.Add( PieceKind.LaunchPad, new( 1590, 1350 + j * 200 + side, 975 ), 180, decks[j * 3] );
		// A second storey for anyone who wants to go higher.
		kit.Add( PieceKind.JumpPad, new( 2050, 1750, 975 ), 0, decks[2 * 3 + 2] );
		kit.Platform( 2150, 1850, 1, 1, 975, 1150 );

		// Home: launch pads on the near corner of the last island, pointing at the big one.
		var out_ = Rotation.FromYaw( Homeward );
		var last = Rim( ground, Drop.X, Drop.Y - 100, Homeward ) - out_.Forward * 60;
		foreach ( int side in new[] { -60, 0, 60 } )
		{
			var p = last + out_.Left * side;
			kit.Lay( PieceKind.LaunchPad, p.x, p.y, Homeward );
		}
		var lead = last - out_.Forward * 180;
		kit.Strips( lead.x, lead.y, Homeward, 1 );
		return kit.List;
	}

	static Route[] Routes( Ground ground )
	{
		Vector3 G( float x, float y ) => new( x, y, ground.HeightAt( x, y ) );
		var out_ = Rotation.FromYaw( Homeward ).Forward;
		var last = Rim( ground, Drop.X, Drop.Y - 100, Homeward );
		var from = last - out_ * 700;
		return new[]
		{
			new Route( "Up one", new[] { G( -3300, -700 ), Rim( ground, -2400, -700, 0 ), G( -100, -700 ) } ),
			new Route( "Up two", new[] { G( -700, -700 ), Rim( ground, -100, -700, 0 ), G( 2100, -700 ) } ),
			new Route( "Up three", new[] { G( 1950, -1000 ), Rim( ground, 1950, -500, 90 ), G( 1950, 1000 ) } ),
			new Route( "Tower", new[] { G( 1950, 500 ), G( 1950, 1100 ), new Vector3( 1950, 2000, 975 ) } ),
			new Route( "Long drop", new[] { new Vector3( 2080, 1750, 975 ), new Vector3( 1590, 1750, 975 ), G( -900, 1750 ) } ),
			new Route( "Home", new[] { G( from.x, from.y ), last, G( last.x + out_.x * 1900, last.y + out_.y * 1900 ) } )
		};
	}

	static IEnumerable<SceneryItem> Plant( Ground ground )
	{
		bool Open( float x, float y ) => Nearest( x, y ) is var (isle, d) && d < (isle == Home ? -560 : isle.RadiusX > 1200 ? -480 : -2000);
		var grove = new Planter( Look, ground, 7409, Open );
		grove.Plant( "harbor_beacon", 5250, 4500, 1, 210, 230, true );
		for ( int k = 0; k < Isles.Length; k++ )
		{
			var isle = Isles[k];
			int stands = (int)((isle.RadiusX + isle.RadiusY) / 125);
			for ( int i = 0; i < stands; i++ )
			{
				float angle = grove.Dice.Range( 0, MathF.Tau ), far = grove.Dice.Range( .55f, .93f );
				bool rocks = grove.Dice.Pick( 3 ) == 0;
				grove.Stand( isle.X + MathF.Cos( angle ) * isle.RadiusX * far, isle.Y + MathF.Sin( angle ) * isle.RadiusY * far, 210, 2 + grove.Dice.Pick( 3 ), rocks, 3, 260 );
			}
		}
		foreach ( var (x, y, yaw) in new[] { (-3000f, -1180f, 90f), (-3000, -220, -90), (-1950, -1180, 90), (-1950, -220, -90) } ) grove.Plant( "work_lamp", x, y, 1, yaw, 0 );
		return grove.List;
	}

	static Marking[] Lines()
	{
		var list = new List<Marking>();
		for ( int i = -3; i <= 3; i++ ) list.Add( new( new( -2980, -700 + i * 60 ), new( 60, 14 ), 0, Paint.Ivory ) );
		return list.ToArray();
	}

	/// <summary>Paved run-ups on the turf show the way round.</summary>
	static float Lane( Vector3 p )
	{
		float a = Shape.Box( p.x + 350, p.y + 700, 3050, 190, 40 );
		float b = Shape.Box( p.x - 1950, p.y - 700, 190, 1590, 40 );
		return MathF.Min( a, b );
	}

	public static WorldLook Look { get; } = new()
	{
		Preset = new()
		{
			Key = "cloudworks", Name = "Cloudworks", Line = "Mind the gaps", Cells = 160, Height = Height, Land = Land, Water = null, KillZ = Kill,
			Spawn = new( -3200, -700, Home.Z + 1 ), Starter = Starter, Plant = Plant
		},
		Coats = new Coat[] { new( Lane, ( p, n ) => Paint.Slabs( p, new( 146, 148, 140, 255 ), 300 ) ) },
		Markings = Lines(), Routes = Routes, Islands = .5f,
		Menu = new( new( 300, 300, 620 ), 4300, 1250, 206, 62 ),
		Overview = new( new( 0, 300, 350 ), 9400, 3500, 214, 60 ),
		Sky = new()
		{
			Horizon = new( 224, 188, 164, 255 ), Low = new( 134, 184, 208, 255 ), Mid = new( 78, 150, 200, 255 ), High = new( 44, 104, 176, 255 ),
			Sun = Rotation.From( 44, -40, 0 ), Haze = new( .50f, .64f, .73f )
		}
	};
}
