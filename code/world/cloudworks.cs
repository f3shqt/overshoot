namespace Overshoot;

internal static class Cloudworks
{
	const float FallLine = 130;
	const float MainLineY = -700, ThirdHopX = 1950;
	const float TowerDeckTop = 975;
	const float HomewardYaw = -150;

	readonly record struct Isle( float X, float Y, float RadiusX, float RadiusY, float Height )
	{
		public bool IsLarge => RadiusX > 1200;

		public float SignedDistanceTo( float x, float y )
		{
			float radiiAway = Shape.Length( (x - X) / RadiusX, (y - Y) / RadiusY );
			float raggedness = 90 * Shape.Noise( x / 420, y / 420, 51 ) + 50 * Shape.Noise( x / 230, y / 230, 52 );
			return (radiiAway - 1) * MathF.Min( RadiusX, RadiusY ) + raggedness * (IsLarge ? 1.4f : .7f);
		}
	}

	static readonly Isle Home = new( -3900, -700, 2350, 2250, 500 ), LongDrop = new( -780, 1790, 1520, 760, 700 );
	static readonly Isle[] Isles =
	{
		Home, new( -350, -700, 950, 560, 600 ), new( 1800, -700, 950, 700, 700 ), new( 1950, 1700, 640, 1430, 800 ), LongDrop,
		new( -500, -4100, 1750, 1500, 500 ), new( 4700, -2700, 1500, 1700, 640 ), new( 4900, 4300, 1400, 1300, 980 ), new( -4200, 4600, 1500, 1250, 620 ),
		new( 1100, 5100, 900, 700, 860 ), new( 3900, 900, 420, 480, 760 ), new( -2100, 3900, 330, 300, 560 ), new( 2300, -4300, 420, 380, 560 ), new( -6500, 2700, 450, 380, 700 )
	};

	static (Isle Isle, float SignedDistance) Nearest( float x, float y )
	{
		var nearest = (Isle: Isles[0], SignedDistance: float.MaxValue);
		foreach ( var isle in Isles )
		{
			float distance = isle.SignedDistanceTo( x, y );
			if ( distance < nearest.SignedDistance ) nearest = (isle, distance);
		}
		return nearest;
	}

	static bool IsLand( float x, float y ) => Nearest( x, y ).SignedDistance < 0;

	static float Height( float x, float y )
	{
		var (isle, distance) = Nearest( x, y );
		bool isTakeOff = MathF.Abs( y - MainLineY ) < 420 && x is > -3200 and < 2900
			|| MathF.Abs( x - ThirdHopX ) < 420 && y is > -1500 and < 3200
			|| isle == LongDrop;
		if ( isTakeOff ) return isle.Height;
		float brokenRim = Easing.SmoothStep( -330, -120, distance ) * MathF.Max( 0, Shape.Noise( x / 300, y / 300, 53 ) ) * 46;
		return isle.Height + brokenRim;
	}

	static Vector3 LastSpotForPadRow( Ground ground, float x, float y, float yaw )
	{
		const float rowHalfWidth = 90, stepLength = 10;
		var heading = Rotation.FromYaw( yaw );
		var step = heading.Forward * stepLength;
		var spot = new Vector3( x, y, 0 );
		bool HasGroundUnderRow( Vector3 centre ) =>
			ground.IsSolid( centre ) && ground.IsSolid( centre + heading.Left * rowHalfWidth ) && ground.IsSolid( centre - heading.Left * rowHalfWidth );

		while ( HasGroundUnderRow( spot + step ) ) spot += step;
		return spot.WithZ( ground.HeightAt( spot ) );
	}

	static Vector3 HomewardTakeOff( Ground ground ) => LastSpotForPadRow( ground, LongDrop.X, LongDrop.Y - 100, HomewardYaw );

	static IEnumerable<Piece> Starter( Ground ground )
	{
		var parts = new Parts( ground );
		parts.AddOnGround( PieceKind.Boombox, -3050, -510, 215 );
		AddHop( parts, ground, -2400, MainLineY, 0, 2 );
		AddHop( parts, ground, -100, MainLineY, 0, 1 );
		AddHop( parts, ground, ThirdHopX, -500, 90, 1 );
		AddTower( parts );
		AddFlightHome( parts, ground );
		return parts.Pieces;
	}

	static void AddHop( Parts parts, Ground ground, float x, float y, float yaw, int strips )
	{
		var forward = Rotation.FromYaw( yaw ).Forward;
		var padRow = LastSpotForPadRow( ground, x, y, yaw ) - forward * 50;
		parts.AddPadRow( PieceKind.JumpPad, padRow, yaw );
		var firstStrip = padRow - forward * (30 + 50 + 100 * (strips - 1));
		parts.AddStrips( firstStrip.x, firstStrip.y, yaw, strips );
	}

	static void AddTower( Parts parts )
	{
		foreach ( int offset in Parts.PadRowOffsets ) parts.AddOnGround( PieceKind.JumpPad, ThirdHopX + offset, 1100, 90 );
		var tower = parts.AddPlatform( 1550, 1250, 3, 4, 800, TowerDeckTop );
		for ( int row = 1; row < 4; row++ )
			foreach ( int offset in Parts.PadRowOffsets )
				parts.Add( PieceKind.LaunchPad, new( 1590, 1350 + row * 200 + offset, TowerDeckTop ), 180, tower.DeckAt( 0, row ) );
		parts.Add( PieceKind.JumpPad, new( 2050, 1750, TowerDeckTop ), 0, tower.DeckAt( 2, 2 ) );
		parts.AddPlatform( 2150, 1850, 1, 1, TowerDeckTop, 1150 );
	}

	static void AddFlightHome( Parts parts, Ground ground )
	{
		var forward = Rotation.FromYaw( HomewardYaw ).Forward;
		var padRow = HomewardTakeOff( ground ) - forward * 60;
		parts.AddPadRow( PieceKind.LaunchPad, padRow, HomewardYaw );
		var strip = padRow - forward * 180;
		parts.AddStrips( strip.x, strip.y, HomewardYaw, 1 );
	}

	static Route[] Routes( Ground ground )
	{
		Vector3 OnGround( float x, float y ) => new( x, y, ground.HeightAt( x, y ) );
		var homeward = Rotation.FromYaw( HomewardYaw ).Forward;
		var takeOff = HomewardTakeOff( ground );
		var runUp = takeOff - homeward * 700;
		return new[]
		{
			new Route( "Up one", new[] { OnGround( -3300, MainLineY ), LastSpotForPadRow( ground, -2400, MainLineY, 0 ), OnGround( -100, MainLineY ) } ),
			new Route( "Up two", new[] { OnGround( -700, MainLineY ), LastSpotForPadRow( ground, -100, MainLineY, 0 ), OnGround( 2100, MainLineY ) } ),
			new Route( "Up three", new[] { OnGround( ThirdHopX, -1000 ), LastSpotForPadRow( ground, ThirdHopX, -500, 90 ), OnGround( ThirdHopX, 1000 ) } ),
			new Route( "Tower", new[] { OnGround( ThirdHopX, 500 ), OnGround( ThirdHopX, 1100 ), new Vector3( ThirdHopX, 2000, TowerDeckTop ) } ),
			new Route( "Long drop", new[] { new Vector3( 2080, 1750, TowerDeckTop ), new Vector3( 1590, 1750, TowerDeckTop ), OnGround( -900, 1750 ) } ),
			new Route( "Home", new[] { OnGround( runUp.x, runUp.y ), takeOff, OnGround( takeOff.x + homeward.x * 1900, takeOff.y + homeward.y * 1900 ) } )
		};
	}

	static bool IsReservedForBuilding( float x, float y )
	{
		var (isle, distance) = Nearest( x, y );
		float plantedRimWidth = isle == Home ? 560 : isle.IsLarge ? 480 : 2000;
		return distance < -plantedRimWidth;
	}

	static IEnumerable<SceneryItem> Plant( Ground ground )
	{
		var planter = new Planter( Look, ground, 7409, IsReservedForBuilding );
		planter.Plant( SceneryModel.HarborBeacon, 5250, 4500, 210 );
		foreach ( var isle in Isles ) PlantIsle( planter, isle );
		foreach ( var (x, y, yaw) in new[] { (-3000f, -1180f, 90f), (-3000, -220, -90), (-1950, -1180, 90), (-1950, -220, -90) } )
			planter.PlantIfClear( SceneryModel.WorkLamp, x, y, yaw, routeClearance: 0 );
		return planter.Items;
	}

	static void PlantIsle( Planter planter, Isle isle )
	{
		var dice = planter.Dice;
		int stands = (int)((isle.RadiusX + isle.RadiusY) / 125);
		for ( int i = 0; i < stands; i++ )
		{
			float angle = dice.Radians(), radiiAway = dice.Range( .55f, .93f );
			bool isRocky = dice.OneIn( 3 );
			float x = isle.X + MathF.Cos( angle ) * isle.RadiusX * radiiAway, y = isle.Y + MathF.Sin( angle ) * isle.RadiusY * radiiAway;
			planter.PlantCluster( x, y, 210, 2 + dice.Pick( 3 ), isRocky, routeClearance: 260 );
		}
	}

	static float SignedDistanceToPavedRunUps( Vector3 position )
	{
		float mainLine = Shape.SignedDistanceToBox( position.x + 350, position.y - MainLineY, 3050, 190, 40 );
		float thirdIsle = Shape.SignedDistanceToBox( position.x - ThirdHopX, position.y - 700, 190, 1590, 40 );
		return MathF.Min( mainLine, thirdIsle );
	}

	public static WorldLook Look { get; } = new()
	{
		Preset = new()
		{
			Key = "cloudworks", Name = "Cloudworks", Cells = 160, Height = Height, Land = IsLand, Water = null, KillZ = FallLine,
			Spawn = new( -3200, MainLineY, Home.Height + 1 ), StarterPieces = Starter, PlaceScenery = Plant
		},
		CoatsFromTopDown = new Coat[] { new( SignedDistanceToPavedRunUps, ( position, normal ) => Paint.Slabs( position, new( 146, 148, 140, 255 ), 300 ) ) },
		Markings = Marking.StartLine( -2980, MainLineY ).ToArray(), Routes = Routes, DistantIslandChance = .5f,
		Menu = new( new( 300, 300, 620 ), 4300, 1250, 206, 62 ),
		Sky = new()
		{
			Horizon = new( 224, 188, 164, 255 ), Low = new( 134, 184, 208, 255 ), Mid = new( 78, 150, 200, 255 ), High = new( 44, 104, 176, 255 ),
			SunlightDirection = Rotation.From( 44, -40, 0 ), Haze = new( .50f, .64f, .73f )
		}
	};
}
