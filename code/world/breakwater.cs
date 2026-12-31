namespace Overshoot;

internal static class Breakwater
{
	const float RoadHalfWidth = 230, RoadBedHalfWidth = RoadHalfWidth + 60;
	const float SpawnDistance = 1720;
	const float LipX = 1760, LipY = 3600, LipZ = 690;
	const float CliffFootX = LipX - 40;
	const float HighGround = 430;
	const int MaxStands = 160, MaxScenery = 610;
	static readonly Vector2 Bowl = new( -1500, 100 );
	static readonly Vector2 LandingBeach = new( -500, 3650 );
	static readonly Vector2 BuildingMeadow = new( -3700, 250 );

	static readonly Trail Road = Trail.Loop( 45,
		new( -5900, -1100, 60 ), new( -4700, -2000, 60 ), new( -2900, -2150, 60 ), new( -900, -1750, 80 ), new( 1100, -2350, 130 ),
		new( 3100, -2100, 250 ), new( 4600, -900, 400 ), new( 5050, 900, 540 ), new( 4500, 2700, 670 ), new( 3000, 2650, 630 ),
		new( 1900, 1400, 470 ), new( 800, 950, 320 ), new( -400, 1250, 180 ), new( -1700, 2150, 60 ), new( -3200, 2700, 20 ), new( -4900, 2200, 35 ), new( -5900, 700, 55 ) );
	static readonly Trail CliffSpur = Trail.Open( 12, new( 4980, 1300, 575 ), new( 4500, 2700, 675 ), new( 3300, 3500, LipZ ), new( LipX, LipY, LipZ ) );

	static float SignedDistanceToCoast( float x, float y ) =>
		Shape.SignedDistanceToBox( x, y, 6950, 6500, 3200 ) + 520 * Shape.Noise( x / 2500, y / 2500, 31 )
		+ 150 * Shape.Noise( x / 850, y / 850, 32 ) + 3000 * Shape.Hill( x - LandingBeach.x, y - 6400, 3600, 2500 );

	static float Height( float x, float y )
	{
		float coast = SignedDistanceToCoast( x, y );
		float height = Hills( x, y, coast );
		height = RaiseHeadland( height, x, y );
		height = LevelLandingBeach( height, x, y );
		height = DigBowl( height, x, y );
		height = LevelBuildingMeadow( height, x, y );
		height = Shape.SlopeToSeaBed( height, coast, 380 );
		return coast > -200 ? height : LevelRoads( height, x, y );
	}

	static float Hills( float x, float y, float coast )
	{
		float inland = Easing.SmoothStep( -500, -2300, coast );
		float rolling = 20 + inland * (60 + 110 * Shape.Noise( x / 1500, y / 1500, 33 ) + 40 * Shape.Noise( x / 620, y / 620, 34 ));
		float peaks = 640 * Shape.Hill( x - 700, y + 4700, 2600, 1300 ) + 520 * Shape.Hill( x + 3900, y + 4300, 1500, 1300 ) + 560 * Shape.Hill( x - 2900, y + 200, 1500, 1500 );
		return rolling + peaks;
	}

	static float RaiseHeadland( float ground, float x, float y )
	{
		float sheerTowardsBeachAndSea = MathF.Max( Easing.SmoothStep( 2300, 1700, x ), Easing.SmoothStep( 3900, 4400, y ) );
		float slopeWidth = Easing.Mix( 1500, 190, sheerTowardsBeachAndSea );
		return Easing.Mix( LipZ, ground, Easing.SmoothStep( 0, slopeWidth, Shape.SignedDistanceToBox( x - 3130, y - 3560, 1500, 900, 380 ) ) );
	}

	static float LevelLandingBeach( float ground, float x, float y )
	{
		if ( x >= CliffFootX ) return ground;
		float beach = 6 - 22 * Easing.SmoothStep( 3600, 4600, y );
		return Easing.Mix( beach, ground, Easing.SmoothStep( 0, 620, Shape.SignedDistanceToBox( x - LandingBeach.x, y - LandingBeach.y, 2150, 900, 500 ) ) );
	}

	static float DigBowl( float ground, float x, float y )
	{
		float distance = Shape.Length( x - Bowl.x, y - Bowl.y );
		float height = Easing.Mix( ground, 105, Easing.SmoothStep( 1750, 1100, distance ) );
		if ( distance >= 1050 ) return height;
		float raisedRim = 26 * Easing.SmoothStep( 1050, 960, distance ) * Easing.SmoothStep( 700, 900, distance );
		return height - (150 * Easing.SmoothStep( 960, 260, distance ) - raisedRim);
	}

	static float LevelBuildingMeadow( float ground, float x, float y ) =>
		Easing.Mix( 70, ground, Easing.SmoothStep( 0, 420, Shape.SignedDistanceToBox( x - BuildingMeadow.x, y - BuildingMeadow.y, 1020, 1020, 250 ) ) );

	static float LevelRoads( float ground, float x, float y )
	{
		float height = Road.LevelGround( ground, x, y, RoadBedHalfWidth, 520 );
		height = CliffSpur.LevelGround( height, x, y, RoadBedHalfWidth, 420 );
		bool isBelowCliff = x < CliffFootX && y > 2700;
		return isBelowCliff ? MathF.Min( height, Easing.Mix( LipZ, 6, Easing.SmoothStep( CliffFootX, LipX - 240, x ) ) ) : height;
	}

	static float SignedDistanceToRoads( Vector3 position )
	{
		float road = Road.DistanceTo( position.x, position.y ) - RoadHalfWidth;
		float spur = position.x > LipX - 60 ? CliffSpur.DistanceTo( position.x, position.y ) - RoadHalfWidth : Coat.FarOutside;
		return MathF.Min( road, spur ) + 14 * Shape.Noise( position.x / 240, position.y / 240, 36 );
	}

	static float SignedDistanceToSand( Vector3 position )
	{
		float shore = position.z + 14 - 20 * Shape.Noise( position.x / 380, position.y / 380, 37 );
		float beach = Shape.SignedDistanceToBox( position.x - LandingBeach.x, position.y - LandingBeach.y - 150, 2230, 1100, 600 ) + 90 * Shape.Noise( position.x / 420, position.y / 420, 38 );
		return MathF.Min( shore, position.z < 60 ? beach : Coat.FarOutside );
	}

	static IEnumerable<Piece> Starter( Ground ground )
	{
		var parts = new Parts( ground );
		var (spawn, spawnYaw) = Road.At( SpawnDistance );
		var boombox = spawn + Rotation.FromYaw( spawnYaw ) * new Vector3( 170, 175, 0 );
		parts.AddOnGround( PieceKind.Boombox, boombox.x, boombox.y, spawnYaw + 215 );

		parts.AddStripsAlong( Road, 2250, 2 );
		// One strip at the start of each straight, so a bend never follows closer than a second behind.
		foreach ( float distance in new[] { 5900f, 15900, 20800 } ) parts.AddStripsAlong( Road, distance, 1 );

		AddCliffLaunch( parts );
		AddBowlKickers( parts );
		foreach ( int x in new[] { -2300, -2700 } ) parts.Add( PieceKind.SurfBank, new( x, 4200, ground.HeightAt( x, 4200 ) - 6 ), 90 );
		return parts.Pieces;
	}

	static void AddCliffLaunch( Parts parts )
	{
		parts.AddStripsAlong( CliffSpur, CliffSpur.Length - 900, 3 );
		foreach ( int offset in Parts.PadRowOffsets ) parts.AddOnGround( PieceKind.LaunchPad, LipX + 90, LipY + offset, 180 );
	}

	static void AddBowlKickers( Parts parts )
	{
		foreach ( int side in new[] { -1, 1 } )
		{
			parts.AddOnGround( PieceKind.JumpPad, Bowl.x + side * 860, Bowl.y, side > 0 ? 180 : 0 );
			parts.AddOnGround( PieceKind.BoostStrip, Bowl.x, Bowl.y + side * 420, side > 0 ? -90 : 90 );
		}
	}

	static Route[] Routes( Ground ground )
	{
		var landing = new Vector3( -2300, LipY + 40, 0 );
		return new[]
		{
			new Route( "Cliff jump", CliffSpur.PointsBetween( 1700, CliffSpur.Length ).Append( landing ).ToArray() ),
			new Route( "Loop", Road.PointsBetween( SpawnDistance, Road.Length ) )
		};
	}

	static bool IsReservedForBuilding( float x, float y )
	{
		bool isOnLandingBeach = Shape.SignedDistanceToBox( x - LandingBeach.x, y - LandingBeach.y, 2250, 900, 300 ) < 0;
		bool isInBowl = Shape.Length( x - Bowl.x, y - Bowl.y ) < 1120;
		bool isInMeadow = Shape.SignedDistanceToBox( x - BuildingMeadow.x, y - BuildingMeadow.y, 1000, 1000, 200 ) < 0;
		bool isAtCliffLip = x is > 1200 and < 2300 && MathF.Abs( y - LipY ) < 700;
		return isOnLandingBeach || isInBowl || isInMeadow || isAtCliffLip;
	}

	static IEnumerable<SceneryItem> Plant( Ground ground )
	{
		var planter = new Planter( Look, ground, 5203, IsReservedForBuilding );
		var dice = planter.Dice;
		planter.Plant( SceneryModel.HarborBeacon, 3900, 4120, 200 );
		for ( int i = 0; i < MaxStands && planter.Items.Count < MaxScenery; i++ )
		{
			float x = dice.Range( -6600, 6600 ), y = dice.Range( -6300, 6300 );
			if ( SignedDistanceToCoast( x, y ) > -260 ) continue;
			bool isRocky = dice.OneIn( ground.HeightAt( x, y ) > HighGround ? 2 : 6 );
			planter.PlantCluster( x, y, 400, 4 + dice.Pick( 5 ), isRocky, routeClearance: 290 );
		}
		foreach ( var (x, y) in new[] { (1480f, 2750f), (1420, 2600), (1540, 4420), (1400, 4480), (1330, 2690) } )
			planter.PlantIfClear( SceneryModel.SlateOutcrop, x, y, dice.Yaw(), 1.4f, 600 );
		planter.Float( SceneryModel.CoastalFreighter, -2600, 9200, 24 );
		foreach ( var (x, y) in new[] { (-3100f, 5900f), (-1500, 5750), (300, 5800), (2000, 6100) } ) planter.Float( SceneryModel.BellBuoy, x, y, x );
		return planter.Items;
	}

	public static WorldLook Look { get; } = new()
	{
		Preset = new()
		{
			Key = "breakwater", Name = "Breakwater", Cells = 160, Height = Height, Water = Shape.SeaLevel, KillZ = -300,
			Spawn = Road.At( SpawnDistance ).Point + Vector3.Up, SpawnYaw = Road.At( SpawnDistance ).Yaw, StarterPieces = Starter, PlaceScenery = Plant
		},
		CoatsFromTopDown = new Coat[]
		{
			new( SignedDistanceToRoads, ( position, normal ) => Paint.Clay ),
			new( SignedDistanceToSand, Paint.Sand )
		},
		Routes = Routes, DistantIslandChance = .42f,
		Menu = new( new( 1500, 3500, 420 ), 3300, 760, 128, 62 ),
		Sky = new() { Horizon = new( 228, 182, 146, 255 ), Low = new( 124, 178, 196, 255 ), SunlightDirection = Rotation.From( 38, -58, 0 ) }
	};
}
