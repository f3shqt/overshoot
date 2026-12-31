namespace Overshoot;

internal static class Yard
{
	const float RunwayStart = -4600;
	const float InlandOfSand = 100;
	const int EdgeStands = 74, Buoys = 9;

	static float SignedDistanceToCoast( float x, float y ) =>
		Shape.SignedDistanceToBox( x, y, 7050, 7050, 2300 ) + 170 * Shape.Noise( x / 1500, y / 1500, 21 ) + 50 * Shape.Noise( x / 520, y / 520, 22 );

	static float Height( float x, float y )
	{
		float coast = SignedDistanceToCoast( x, y );
		if ( coast < -1250 ) return 0;
		float dunes = Easing.SmoothStep( -1250, -900, coast ) * Easing.SmoothStep( -330, -620, coast ) * MathF.Max( 0, 34 + 62 * Shape.Noise( x / 430, y / 430, 23 ) );
		return Shape.SlopeToSeaBed( dunes, coast, 420 );
	}

	static float SignedDistanceToRunway( Vector3 position )
	{
		float strip = Shape.SignedDistanceToBox( position.x + 1950, position.y, 3250, 400, 60 );
		float spawnApron = Shape.SignedDistanceToBox( position.x + 4500, position.y - 100, 700, 800, 200 );
		return MathF.Min( strip, spawnApron );
	}

	static float SignedDistanceToSand( Vector3 position ) =>
		SignedDistanceToCoast( position.x, position.y ) < -900 ? InlandOfSand : position.z + 18 - 16 * Shape.Noise( position.x / 340, position.y / 340, 24 );

	static IEnumerable<Piece> Starter( Ground ground )
	{
		var parts = new Parts( ground );
		parts.Add( PieceKind.Boombox, new( RunwayStart + 190, 185, 0 ), 215 );
		AddOpeningJump( parts );
		AddRooftop( parts );
		AddSurfBanks( parts );
		return parts.Pieces;
	}

	static void AddOpeningJump( Parts parts )
	{
		parts.AddStrips( RunwayStart + 350, 0, 0, 3 );
		foreach ( int y in new[] { -50, 50 } ) parts.Add( PieceKind.LongRamp, new( RunwayStart + 675, y, 0 ) );
		var platform = parts.AddPlatform( RunwayStart + 750, -100, 1, 1, 0, 75 );
		foreach ( int y in Parts.PadRowOffsets ) parts.Add( PieceKind.JumpPad, new( RunwayStart + 780, y, 75 ), 0, platform.DeckAt( 0, 0 ) );
	}

	static void AddRooftop( Parts parts )
	{
		parts.AddPlatform( RunwayStart + 1050, -200, 4, 2, 0, 150 );
		for ( int i = 0; i < 4; i++ ) parts.Add( PieceKind.LongRamp, new( RunwayStart + 2125, -150 + i * 100, 0 ) );
		var landing = parts.AddPlatform( RunwayStart + 2200, -200, 3, 2, 0, 75 );
		for ( int row = 0; row < 2; row++ )
			for ( int i = 0; i < 3; i++ )
				parts.Add( PieceKind.LaunchPad, new( RunwayStart + 2750, -200 + 200 * row + 40 + i * 60, 75 ), 0, landing.DeckAt( 2, row ) );
	}

	static void AddSurfBanks( Parts parts )
	{
		parts.AddStrips( RunwayStart + 450, 400, 0, 2 );
		parts.AddOnGround( PieceKind.LaunchPad, RunwayStart + 700, 410, 14 );
		for ( int i = 0; i < 3; i++ ) parts.Add( PieceKind.SurfBank, new( RunwayStart + 1100 + i * 400, 620, 0 ), 90 );
	}

	static Route[] Routes( Ground ground ) => new[]
	{
		new Route( "Runway", new Vector3[] { new( RunwayStart, 0, 0 ), new( RunwayStart + 780, 0, 75 ), new( RunwayStart + 5200, 0, 0 ) } ),
		new Route( "Surf bank", new Vector3[] { new( RunwayStart + 200, 340, 0 ), new( RunwayStart + 440, 400, 0 ), new( RunwayStart + 700, 410, 0 ), new( RunwayStart + 1100, 600, 80 ), new( RunwayStart + 2600, 460, 0 ) }, IsSurf: true )
	};

	static IEnumerable<Marking> RunwayMarkings()
	{
		static Marking Bar( float x, float y, float length, float width, Color32 tint ) => new( new( x, y ), new( length / 2, width / 2 ), 0, tint );

		var distanceTick = Facets.Shade( Paint.Ivory, -8 );
		foreach ( int side in new[] { -1, 1 } ) yield return Bar( -1650, 360 * side, 5700, 10, Paint.Ivory );
		yield return Bar( RunwayStart + 120, 0, 14, 420, Paint.Ivory );
		foreach ( int i in new[] { -3, -2, -1, 1, 2, 3 } ) yield return Bar( RunwayStart + 210, i * 58, 110, 22, Paint.Ivory );
		for ( float x = RunwayStart + 3200; x < 1100; x += 500 )
			foreach ( int side in new[] { -1, 1 } ) yield return Bar( x, 290 * side, 14, 110, distanceTick );
		for ( float x = RunwayStart + 3400; x < 1000; x += 250 ) yield return Bar( x, 0, 110, 12, Paint.Ivory );
	}

	static IEnumerable<SceneryItem> Plant( Ground ground )
	{
		var planter = new Planter( Look, ground, 4101, ( x, y ) => SignedDistanceToCoast( x, y ) < -1180 );
		planter.Plant( SceneryModel.HarborBeacon, 5950, 5650, 220 );
		PlantRunwayLamps( planter );
		PlantTreesAlongCoast( planter );
		FloatBuoys( planter );
		planter.Float( SceneryModel.CoastalFreighter, 10400, 2600, 112 );
		return planter.Items;
	}

	static void PlantRunwayLamps( Planter planter )
	{
		float LampX( int i ) => -4900 + i * 1200;
		foreach ( int i in new[] { 0, 1, 2, 3, 4, 5 } ) planter.Plant( SceneryModel.WorkLamp, LampX( i ), -455, 90 );
		foreach ( int i in new[] { 0, 3, 4, 5 } ) planter.Plant( SceneryModel.WorkLamp, LampX( i ), 455, -90 );
	}

	static void PlantTreesAlongCoast( Planter planter )
	{
		for ( int i = 0; i < EdgeStands; i++ )
		{
			float angle = i * MathF.Tau / EdgeStands + planter.Dice.Range( -.03f, .03f );
			var direction = new Vector2( MathF.Cos( angle ), MathF.Sin( angle ) );
			float distance = 5200;
			while ( distance < 10000 && SignedDistanceToCoast( direction.x * distance, direction.y * distance ) < -1050 ) distance += 40;
			distance += planter.Dice.Range( 0, 560 );
			bool isIslandCorner = MathF.Abs( MathF.Sin( angle * 2 ) ) > .55f;
			int variety = planter.Dice.Pick( 10 );
			int bigCount = isIslandCorner ? 4 + planter.Dice.Pick( 3 ) : variety < 5 ? 2 : 0;
			planter.PlantCluster( direction.x * distance, direction.y * distance, 330, bigCount, isRocky: variety < 3, smallCount: 4 );
		}
	}

	static void FloatBuoys( Planter planter )
	{
		for ( int i = 0; i < Buoys; i++ )
		{
			float angle = .4f + i * MathF.Tau / Buoys;
			float distance = 6000;
			while ( SignedDistanceToCoast( MathF.Cos( angle ) * distance, MathF.Sin( angle ) * distance ) < 650 ) distance += 50;
			planter.Float( SceneryModel.BellBuoy, MathF.Cos( angle ) * distance, MathF.Sin( angle ) * distance, i * 40 );
		}
	}

	public static WorldLook Look { get; } = new()
	{
		Preset = new()
		{
			Key = "yard", Name = "The Yard", Cells = 160, Height = Height, Water = Shape.SeaLevel, KillZ = -300,
			Spawn = new( RunwayStart, 0, 1 ), StarterPieces = Starter, PlaceScenery = Plant
		},
		CoatsFromTopDown = new Coat[]
		{
			new( SignedDistanceToRunway, ( position, normal ) => Paint.Slabs( position, Paint.Paving ) ),
			new( SignedDistanceToSand, Paint.Sand )
		},
		Markings = RunwayMarkings().ToArray(), Routes = Routes, DistantIslandChance = .16f,
		Menu = new( new( RunwayStart + 1500, 60, 120 ), 2500, 760, 205, 62 )
	};
}
