namespace Overshoot;

/// <summary>The Yard: a flat coastal test ground with one line down the middle of its runway.</summary>
internal static class Yard
{
	const float Water = -60;
	/// <summary>The line starts here and runs along +X.</summary>
	public const float Start = -4600;

	static float Coast( float x, float y ) => Shape.Box( x, y, 7050, 7050, 2300 ) + 170 * Shape.Noise( x / 1500, y / 1500, 21 ) + 50 * Shape.Noise( x / 520, y / 520, 22 );

	static float Height( float x, float y )
	{
		float d = Coast( x, y );
		if ( d < -1250 ) return 0;
		float dunes = Shape.Ease( -1250, -900, d ) * Shape.Ease( -330, -620, d ) * MathF.Max( 0, 34 + 62 * Shape.Noise( x / 430, y / 430, 23 ) );
		return Shape.Shore( d, dunes, Water, 420 );
	}

	/// <summary>Runway with a wider apron round the spawn.</summary>
	static float Runway( Vector3 p ) => MathF.Min( Shape.Box( p.x + 1950, p.y, 3250, 400, 60 ), Shape.Box( p.x + 4500, p.y - 100, 700, 800, 200 ) );

	static IEnumerable<Piece> Starter( Ground ground )
	{
		var kit = new Parts( ground );
		float s = Start;
		kit.Add( PieceKind.Buggy, new( s + 60, -230, 0 ) );
		kit.Add( PieceKind.Boombox, new( s + 190, 185, 0 ), 215 );

		// Three strips, the ramp, and a row of jump pads right behind its lip. The buggy leaves the ground there,
		// so pads any farther in would pass under it.
		kit.Strips( s + 350, 0, 0, 3 );
		foreach ( int side in new[] { -50, 50 } ) kit.Add( PieceKind.LongRamp, new( s + 675, side, 0 ) );
		var decks = kit.Platform( s + 750, -100, 1, 1, 0, 75 );
		foreach ( int y in new[] { -60, 0, 60 } ) kit.Add( PieceKind.JumpPad, new( s + 780, y, 75 ), 0, decks[0] );

		// The rooftop. A walk clears the gap. A full run flies the whole roof and lands on the far deck.
		kit.Platform( s + 1050, -200, 4, 2, 0, 150 );
		for ( int i = 0; i < 4; i++ ) kit.Add( PieceKind.LongRamp, new( s + 2125, -150 + i * 100, 0 ) );
		var last = kit.Platform( s + 2200, -200, 3, 2, 0, 75 );
		foreach ( int side in new[] { 0, 1 } )
			for ( int i = 0; i < 3; i++ )
				kit.Add( PieceKind.LaunchPad, new( s + 2750, -200 + 200 * side + 40 + i * 60, 75 ), 0, last[side * 3 + 2] );

		// A short surf bank beside the runway, climbing away from it. The pad throws the rider on to the face.
		kit.Strips( s + 450, 400, 0, 2 );
		kit.Lay( PieceKind.LaunchPad, s + 700, 410, 14 );
		for ( int i = 0; i < 3; i++ ) kit.Add( PieceKind.SurfBank, new( s + 1100 + i * 400, 620, 0 ), 90 );
		return kit.List;
	}

	static Route[] Routes( Ground ground ) => new[]
	{
		new Route( "Runway", new Vector3[] { new( Start, 0, 0 ), new( Start + 780, 0, 75 ), new( Start + 5200, 0, 0 ) } ),
		new Route( "Surf bank", new Vector3[] { new( Start + 200, 340, 0 ), new( Start + 440, 400, 0 ), new( Start + 700, 410, 0 ), new( Start + 1100, 600, 80 ), new( Start + 2600, 460, 0 ) }, true )
	};

	static Marking[] Lines()
	{
		var list = new List<Marking>();
		void Bar( float x, float y, float dx, float dy, Color32? tint = null ) => list.Add( new( new( x, y ), new( dx / 2, dy / 2 ), 0, tint ?? Paint.Ivory ) );
		foreach ( int side in new[] { -1, 1 } ) Bar( -1650, 360 * side, 5700, 10 );
		// Start line, threshold bars and distance ticks every 500.
		Bar( Start + 120, 0, 14, 420 );
		for ( int i = -3; i <= 3; i++ ) if ( i != 0 ) Bar( Start + 210, i * 58, 110, 22 );
		for ( float x = Start + 3200; x < 1100; x += 500 )
			foreach ( int side in new[] { -1, 1 } ) Bar( x, 290 * side, 14, 110, Facets.Shade( Paint.Ivory, -8 ) );
		for ( float x = Start + 3400; x < 1000; x += 250 ) Bar( x, 0, 110, 12 );
		// Parking bay for the buggy.
		var amber = new Color32( 210, 146, 56, 255 );
		Bar( Start + 60, -270, 150, 8, amber );
		Bar( Start - 15, -230, 8, 88, amber );
		return list.ToArray();
	}

	static IEnumerable<SceneryItem> Plant( Ground ground )
	{
		// Everything inland of the dunes stays empty for building.
		var grove = new Planter( Look, ground, 4101, ( x, y ) => Coast( x, y ) < -1180 );
		grove.Plant( "harbor_beacon", 5950, 5650, 1, 220, 230, true );
		foreach ( int side in new[] { -1, 1 } )
			for ( int i = 0; i < 6; i++ ) if ( side < 0 || i is 0 or > 2 ) grove.Plant( "work_lamp", -4900 + i * 1200, 455 * side, 1, side > 0 ? -90 : 90, 0, true );
		for ( int i = 0; i < 74; i++ )
		{
			float angle = i * MathF.Tau / 74 + grove.Dice.Range( -.03f, .03f );
			var ray = new Vector2( MathF.Cos( angle ), MathF.Sin( angle ) );
			float far = 5200;
			while ( far < 10000 && Coast( ray.x * far, ray.y * far ) < -1050 ) far += 40;
			far += grove.Dice.Range( 0, 560 );
			// Stands gather at the corners and leave long open views of the sea between them.
			float corner = MathF.Abs( MathF.Sin( angle * 2 ) );
			int kind = grove.Dice.Pick( 10 );
			bool rocks = kind < 3;
			int big = corner > .55f ? 4 + grove.Dice.Pick( 3 ) : kind < 5 ? 2 : 0;
			grove.Stand( ray.x * far, ray.y * far, 330, big, rocks, 4 );
		}
		for ( int i = 0; i < 9; i++ )
		{
			float angle = .4f + i * MathF.Tau / 9;
			float far = 6000;
			while ( Coast( MathF.Cos( angle ) * far, MathF.Sin( angle ) * far ) < 650 ) far += 50;
			grove.Float( "bell_buoy", MathF.Cos( angle ) * far, MathF.Sin( angle ) * far, i * 40 );
		}
		grove.Float( "coastal_freighter", 10400, 2600, 112 );
		return grove.List;
	}

	public static WorldLook Look { get; } = new()
	{
		Preset = new()
		{
			Key = "yard", Name = "The Yard", Line = "Flat, open and yours", Cells = 160, Height = Height, Water = Water, KillZ = -300,
			Spawn = new( Start, 0, 1 ), Starter = Starter, Plant = Plant
		},
		Coats = new Coat[]
		{
			new( Runway, ( p, n ) => Paint.Slabs( p, Paint.Paving ) ),
			new( p => Coast( p.x, p.y ) < -900 ? 100 : p.z + 18 - 16 * Shape.Noise( p.x / 340, p.y / 340, 24 ), ( p, n ) => p.z < Water + 14 ? Paint.Damp : Paint.Sand )
		},
		Markings = Lines(), Routes = Routes, Islands = .16f,
		Menu = new( new( Start + 1500, 60, 120 ), 2500, 760, 205, 62 ),
		Overview = new( new( -900, 0, 0 ), 9600, 3600, 214, 58 )
	};
}
