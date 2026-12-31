namespace Overshoot;

internal static class Spillway
{
	const float TopLevel = 900, BasinLevel = 100;
	const float ChannelHalfWidth = 210, ChannelWallWidth = 330;
	const float RidgeStartX = -560, RidgeEndX = 4000, RidgeY = 2600, RidgeHalfWidth = 330;
	const float RidgeStartHeight = 770, RidgeEndHeight = BasinLevel + 20;
	const float BenchEndX = RidgeStartX - 30;
	const float QuayWallWidth = 120, QuayDepth = 40;
	const float SpawnX = -4900;

	static readonly (float X, float Height)[] TerraceSteps = { (-3200, 700), (-800, 500), (1600, 300), (3900, BasinLevel) };

	static readonly Trail Channel = Trail.Open( 14,
		new( -4500, 0, TopLevel ), new( -4000, 80, 850 ), new( -3150, 500, 620 ), new( -2500, 660, 565 ), new( -1750, 460, 505 ), new( -850, -100, 420 ), new( 0, -560, 345 ), new( 650, -680, 290 ),
		new( 1300, -540, 240 ), new( 2100, -120, 190 ), new( 3000, 160, 140 ), new( 4000, 60, BasinLevel ), new( 4900, -100, BasinLevel ) );
	static readonly Trail Bench = Trail.Open( 20,
		new( -4700, 200, TopLevel ), new( -4100, 1300, TopLevel ), new( -3000, 2350, TopLevel ), new( -1900, 2600, TopLevel ), new( -600, 2600, TopLevel ) );
	static readonly Trail WayBack = Trail.Open( 40,
		new( 4900, -100, BasinLevel ), new( 5450, -1500, BasinLevel ), new( 5150, -3300, BasinLevel ), new( 4000, -4350, 160 ), new( 2000, -4500, 330 ), new( 0, -4450, 500 ),
		new( -2000, -4500, 670 ), new( -4000, -4350, 840 ), new( -5300, -3300, TopLevel ), new( -5650, -1500, TopLevel ), new( -5000, 0, TopLevel ) );

	static float SignedDistanceToCoast( float x, float y ) => Shape.SignedDistanceToBox( x, y, 6950, 6300, 900 ) + 60 * Shape.Noise( x / 1100, y / 1100, 41 );

	static float RidgeHeight( float x ) =>
		Easing.Mix( RidgeStartHeight, RidgeEndHeight, Math.Clamp( (x - RidgeStartX) / (RidgeEndX - RidgeStartX), 0, 1 ) );

	static float TerraceHeight( float x, float y )
	{
		float height = TopLevel, levelAbove = TopLevel;
		int bay = (int)MathF.Floor( y / 1200 );
		foreach ( var (stepX, levelBelow) in TerraceSteps )
		{
			bool isSetBack = MathF.Abs( y ) > 1500 && Shape.ZeroToOne( bay, (int)stepX, 42 ) > .5f;
			float wallX = stepX + (isSetBack ? 200 : 0);
			height += (levelBelow - levelAbove) * Math.Clamp( (x - wallX) / 100, 0, 1 );
			levelAbove = levelBelow;
		}
		return height;
	}

	static float Height( float x, float y )
	{
		float northernHills = Easing.SmoothStep( 3700, 5300, y ) * (260 + 240 * Shape.Noise( x / 1100, y / 900, 43 ));
		float height = TerraceHeight( x, y ) + northernHills;
		if ( x < BenchEndX ) height = Bench.LevelGround( height, x, y, 260, 330 );
		else if ( y > 1000 ) height = RaiseRidge( height, x, y );
		height = WayBack.LevelGround( height, x, y, 260, 420 );
		height = CutChannel( height, x, y );
		return DropAtQuay( height, SignedDistanceToCoast( x, y ) );
	}

	static float RaiseRidge( float ground, float x, float y )
	{
		float ridge = RidgeHeight( x ), fromCrest = MathF.Abs( y - RidgeY );
		if ( fromCrest < RidgeHalfWidth ) return ridge;
		float beyondEnds = MathF.Max( 0, MathF.Max( RidgeStartX - x, x - RidgeEndX ) );
		float distance = Shape.Length( MathF.Max( 0, fromCrest - RidgeHalfWidth ), beyondEnds );
		return MathF.Max( ground, Easing.Mix( ridge, ground, Easing.SmoothStep( 0, 330, distance ) ) );
	}

	static float CutChannel( float ground, float x, float y )
	{
		var (distance, floor) = Channel.Nearest( x, y );
		if ( distance >= ChannelHalfWidth + ChannelWallWidth ) return ground;
		float share = Math.Clamp( (distance - ChannelHalfWidth) / ChannelWallWidth, 0, 1 );
		float halfPipe = share * share * (1.6f - .6f * share);
		return Easing.Mix( floor, ground, halfPipe );
	}

	static float DropAtQuay( float ground, float coast )
	{
		const float quayFoot = Shape.SeaLevel - QuayDepth;
		if ( coast <= 0 ) return ground;
		return coast < QuayWallWidth ? Easing.Mix( ground, quayFoot, coast / QuayWallWidth ) : quayFoot - (coast - QuayWallWidth) * .6f;
	}

	static float SignedDistanceToRoads( Vector3 position )
	{
		float wayBack = WayBack.DistanceTo( position.x, position.y ) - 230;
		float bench = position.x < RidgeStartX + 20 ? Bench.DistanceTo( position.x, position.y ) - 210 : Coat.FarOutside;
		return MathF.Min( wayBack, bench );
	}

	static float SignedDistanceToChannel( Vector3 position ) => Channel.DistanceTo( position.x, position.y ) - ChannelHalfWidth - 10;

	static Color32 ConcreteAndGreen( Vector3 position, Vector3 normal )
	{
		if ( normal.z < .8f ) return Paint.Opaque( Vector3.Lerp( new( 110, 130, 140 ), new( 72, 92, 106 ), Easing.SmoothStep( .8f, .4f, normal.z ) ) );
		if ( IsGreen( position ) ) return Paint.Meadow( position, normal );
		if ( normal.z < .985f ) return new Color32( 132, 142, 142, 255 );
		var concrete = Vector3.Lerp( new( 116, 132, 138 ), new( 168, 158, 134 ), Easing.SmoothStep( 100, 850, position.z ) );
		return Paint.Slabs( position, Paint.Opaque( concrete ), 600 );
	}

	static bool IsGreen( Vector3 position )
	{
		bool isOnNorthernHills = position.y > 3650 + 260 * Shape.Noise( position.x / 700, 3, 44 );
		bool isOvergrown = MathF.Abs( position.y ) > 1500 && Shape.Noise( position.x / 1300, position.y / 1300, 45 ) > .34f;
		bool isAlongQuay = SignedDistanceToCoast( position.x, position.y ) is > -520 and < -160;
		return isOnNorthernHills || isOvergrown || isAlongQuay;
	}

	static IEnumerable<Piece> Starter( Ground ground )
	{
		var parts = new Parts( ground );
		parts.AddOnGround( PieceKind.Boombox, SpawnX + 130, 200, 215 );
		parts.AddStripsAlong( Channel, 380, 1 );
		parts.AddStripsAlong( Channel, 7000, 2 );
		AddHighRoute( parts );
		foreach ( float distance in new[] { 4600f, 6900, 9200 } ) parts.AddStripsAlong( WayBack, distance, 1 );
		AddTerraceJump( parts );
		return parts.Pieces;
	}

	static void AddHighRoute( Parts parts )
	{
		parts.AddStripsAlong( Bench, 2300, 2 );
		parts.AddStripsAlong( Bench, Bench.Length - 700, 3 );
		foreach ( int offset in Parts.PadRowOffsets ) parts.AddOnGround( PieceKind.JumpPad, RidgeStartX - 120, RidgeY + offset, 0 );
		AddSurfBanks( parts, RidgeStartX + 260, 5, 150, 90 );
		AddSurfBanks( parts, RidgeStartX + 2560, 4, -150, -90 );
	}

	static void AddSurfBanks( Parts parts, float startX, int count, float offsetFromCrest, float yaw )
	{
		float ridgePitch = MathF.Atan( (RidgeStartHeight - RidgeEndHeight) / (RidgeEndX - RidgeStartX) ) * 180 / MathF.PI;
		var downhill = Rotation.FromPitch( ridgePitch );
		var step = downhill.Forward * PieceInfo.Of( PieceKind.SurfBank ).Size.y;
		float firstX = startX + step.x / 2;
		var first = new Vector3( firstX, RidgeY + offsetFromCrest, RidgeHeight( firstX ) );
		for ( int i = 0; i < count; i++ ) parts.Add( PieceKind.SurfBank, first + step * i, downhill * Rotation.FromYaw( yaw ) );
	}

	static void AddTerraceJump( Parts parts )
	{
		parts.AddStrips( -2350, -2800, 0, 2 );
		foreach ( int offset in new[] { -50, 50 } ) parts.Add( PieceKind.LongRamp, new( -2025, -2800 + offset, 700 ) );
		var platform = parts.AddPlatform( -1950, -2900, 1, 1, 700, 775 );
		parts.Add( PieceKind.JumpPad, new( -1920, -2800, 775 ), 0, platform.DeckAt( 0, 0 ) );
	}

	static Route[] Routes( Ground ground )
	{
		var downTheBanks = new Vector3[] { new( RidgeStartX + 260, RidgeY + 110, RidgeStartHeight ), new( RidgeStartX + 2300, RidgeY, 500 ), new( RidgeEndX + 500, RidgeY, BasinLevel ) };
		return new[]
		{
			new Route( "Low route", Channel.PointsBetween( 100, Channel.Length ) ),
			new Route( "High route", Bench.PointsBetween( 100, Bench.Length ).Concat( downTheBanks ).ToArray(), IsSurf: true ),
			new Route( "Way back", WayBack.PointsBetween( 0, WayBack.Length ) )
		};
	}

	static bool IsReservedForBuilding( float x, float y )
	{
		float coast = SignedDistanceToCoast( x, y );
		return coast > -120 || y < 3500 && coast < -560;
	}

	static IEnumerable<SceneryItem> Plant( Ground ground )
	{
		var planter = new Planter( Look, ground, 6307, IsReservedForBuilding );
		planter.Plant( SceneryModel.HarborBeacon, 5900, 4900, 230 );
		PlantLamps( planter );
		PlantNorthernHills( planter );
		PlantQuayside( planter );
		planter.Float( SceneryModel.CoastalFreighter, 9300, -1800, 84 );
		foreach ( var (x, y) in new[] { (7900f, 1600f), (7900, -3900), (2300, -7300), (-2700, -7300) } ) planter.Float( SceneryModel.BellBuoy, x, y, x );
		return planter.Items;
	}

	static void PlantLamps( Planter planter )
	{
		void PlantBeside( Trail trail, float distance, float offsetToLeft )
		{
			var (point, yaw) = trail.At( distance );
			var position = point + Rotation.FromYaw( yaw ).Left * offsetToLeft;
			planter.PlantIfClear( SceneryModel.WorkLamp, position.x, position.y, yaw + (offsetToLeft > 0 ? -90 : 90), routeClearance: 0 );
		}
		for ( int i = 0; i < 16; i++ ) PlantBeside( Channel, 700 + i * 560, i % 2 == 0 ? 640 : -640 );
		for ( int i = 0; i < 13; i++ ) PlantBeside( WayBack, 900 + i * 1080, -330 );
	}

	static void PlantNorthernHills( Planter planter )
	{
		var dice = planter.Dice;
		for ( int i = 0; i < 74; i++ )
			planter.PlantCluster( dice.Range( -6500, 6400 ), dice.Range( 3750, 5900 ), 380, 5 + dice.Pick( 4 ), dice.OneIn( 5 ), 2 );
	}

	static void PlantQuayside( Planter planter )
	{
		var dice = planter.Dice;
		for ( int i = 0; i < 70; i++ )
		{
			float along = dice.Range( -1, 1 );
			var (x, y) = dice.Pick( 3 ) switch { 0 => (-6600f, along * 5600), 1 => (6600f, along * 5600), _ => (along * 6300, -5950f) };
			planter.PlantCluster( x, y, 260, 2 + dice.Pick( 3 ), dice.OneIn( 3 ), 2 );
		}
	}

	static IEnumerable<Marking> WayBackCentreLine()
	{
		for ( float distance = 500; distance < WayBack.Length - 300; distance += 300 )
		{
			var (point, yaw) = WayBack.At( distance );
			yield return new( new( point.x, point.y ), new( 60, 6 ), yaw, Paint.Ivory );
		}
	}

	static IEnumerable<Marking> BenchEdgeWarning()
	{
		for ( int i = -4; i <= 4; i++ ) yield return new( new( RidgeStartX - 66, RidgeY + i * 48 ), new( 18, 15 ), 0, new Color32( 208, 146, 58, 255 ) );
	}

	public static WorldLook Look { get; } = new()
	{
		Preset = new()
		{
			Key = "spillway", Name = "Spillway", Cells = 160, Height = Height, Water = Shape.SeaLevel, KillZ = -300,
			Spawn = new( SpawnX, 0, TopLevel + 1 ), StarterPieces = Starter, PlaceScenery = Plant
		},
		Ground = ConcreteAndGreen,
		CoatsFromTopDown = new Coat[]
		{
			new( SignedDistanceToChannel, ( position, normal ) => Paint.Slabs( position, new( 170, 161, 137, 255 ), 300 ) ),
			new( SignedDistanceToRoads, ( position, normal ) => Paint.Slabs( position, new( 88, 106, 116, 255 ), 500 ) )
		},
		Markings = WayBackCentreLine().Concat( BenchEdgeWarning() ).Concat( Marking.StartLine( SpawnX + 330, 0 ) ).ToArray(), Routes = Routes, DistantIslandChance = .3f,
		Menu = new( new( -300, 500, 330 ), 5000, 1150, -24, 60 ),
		Sky = new() { Horizon = new( 230, 188, 138, 255 ), Low = new( 138, 180, 188, 255 ), Mid = new( 88, 152, 186, 255 ), SunlightDirection = Rotation.From( 38, 142, 0 ), Sunlight = new Color( 1, .81f, .59f ) * 1.5f }
	};
}
