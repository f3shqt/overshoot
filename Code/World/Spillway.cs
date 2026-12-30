namespace Overshoot;

/// <summary>Spillway: concrete terraces with a winding channel below, a high line of surf banks above and one road back up.</summary>
internal static class Spillway
{
	const float Water = -60, Top = 900, Basin = 100;
	const float ChannelHalf = 210;
	static readonly (float X, float Z)[] Steps = { (-3200, 700), (-800, 500), (1600, 300), (3900, Basin) };

	/// <summary>Low route. S-bends that always stay under the terraces.</summary>
	static readonly Trail Channel = new( false, 14,
		new( -4500, 0, Top ), new( -4000, 80, 850 ), new( -3150, 500, 620 ), new( -2500, 660, 565 ), new( -1750, 460, 505 ), new( -850, -100, 420 ), new( 0, -560, 345 ), new( 650, -680, 290 ),
		new( 1300, -540, 240 ), new( 2100, -120, 190 ), new( 3000, 160, 140 ), new( 4000, 60, Basin ), new( 4900, -100, Basin ) );
	/// <summary>High route. A level bench, then a ridge that carries the surf banks down.</summary>
	static readonly Trail Bench = new( false, 20, new( -4700, 200, Top ), new( -4100, 1300, Top ), new( -3000, 2350, Top ), new( -1900, 2600, Top ), new( -600, 2600, Top ) );
	const float RidgeX = -560, RidgeEnd = 4000, RidgeY = 2600, RidgeTop = 770;
	/// <summary>Back to the start along the south side.</summary>
	static readonly Trail Back = new( false, 40,
		new( 4900, -100, Basin ), new( 5450, -1500, Basin ), new( 5150, -3300, Basin ), new( 4000, -4350, 160 ), new( 2000, -4500, 330 ), new( 0, -4450, 500 ),
		new( -2000, -4500, 670 ), new( -4000, -4350, 840 ), new( -5300, -3300, Top ), new( -5650, -1500, Top ), new( -5000, 0, Top ) );

	static float Coast( float x, float y ) => Shape.Box( x, y, 6950, 6300, 900 ) + 60 * Shape.Noise( x / 1100, y / 1100, 41 );

	static float RidgeZ( float x ) => Shape.Mix( RidgeTop, Basin + 20, Math.Clamp( (x - RidgeX) / (RidgeEnd - RidgeX), 0, 1 ) );

	static float Terrace( float x, float y )
	{
		float z = Top, was = Top;
		foreach ( var (at, next) in Steps )
		{
			// Each wall steps in and out by whole bays, like a poured retaining wall.
			float bay = MathF.Floor( y / 1200 );
			float line = at + (Shape.Roll( (int)bay, (int)at, 42 ) > .5f ? 200 : 0) * (MathF.Abs( y ) > 1500 ? 1 : 0);
			z += (next - was) * Math.Clamp( (x - line) / 100, 0, 1 );
			was = next;
		}
		return z;
	}

	static float Height( float x, float y )
	{
		float d = Coast( x, y );
		float h = Terrace( x, y );
		// Green hills close the north side.
		h += Shape.Ease( 3700, 5300, y ) * (260 + 240 * Shape.Noise( x / 1100, y / 900, 43 ));
		if ( y > 1000 && x > RidgeX - 400 )
		{
			float beside = MathF.Abs( y - RidgeY ), end = MathF.Max( 0, MathF.Max( RidgeX - x, x - RidgeEnd ) );
			float off = Shape.Length( MathF.Max( 0, beside - 330 ), end );
			if ( x >= RidgeX - 30 ) h = MathF.Max( h, Shape.Mix( RidgeZ( x ), h, Shape.Ease( 0, 330, off ) ) );
			if ( x >= RidgeX - 30 && beside < 330 ) h = RidgeZ( x );
		}
		if ( x < RidgeX - 30 ) h = Bench.Grade( h, x, y, 260, 330 );
		h = Back.Grade( h, x, y, 260, 420 );
		var (off2, z, _) = Channel.Nearest( x, y );
		if ( off2 < ChannelHalf + 330 )
		{
			// Curved sides: flat floor, then a wall that steepens like a half pipe.
			float t = Math.Clamp( (off2 - ChannelHalf) / 330, 0, 1 );
			h = Shape.Mix( z, h, t * t * (1.6f - .6f * t) );
		}
		// The quay: a straight drop into the sea.
		if ( d > 0 ) h = d < 120 ? Shape.Mix( h, Water - 40, d / 120 ) : Water - 40 - (d - 120) * .6f;
		return h;
	}

	static float OnRoad( Vector3 p ) => MathF.Min( Back.Nearest( p.x, p.y ).Distance - 230, p.x < RidgeX + 20 ? Bench.Nearest( p.x, p.y ).Distance - 210 : 1000 );
	static float OnChannel( Vector3 p ) => Channel.Nearest( p.x, p.y ).Distance - ChannelHalf - 10;

	static Color32 Concrete( Vector3 p, Vector3 n )
	{
		if ( n.z < .8f ) return Paint.Of( Vector3.Lerp( new( 110, 130, 140 ), new( 72, 92, 106 ), Shape.Ease( .8f, .4f, n.z ) ) );
		bool green = p.y > 3650 + 260 * Shape.Noise( p.x / 700, 3, 44 ) || Shape.Noise( p.x / 1300, p.y / 1300, 45 ) > .34f && MathF.Abs( p.y ) > 1500;
		if ( green || Coast( p.x, p.y ) > -520 && Coast( p.x, p.y ) < -160 ) return Paint.Meadow( p, n );
		return n.z < .985f ? new Color32( 132, 142, 142, 255 ) : Paint.Slabs( p, Paint.Of( Vector3.Lerp( new( 116, 132, 138 ), new( 168, 158, 134 ), Shape.Ease( 100, 850, p.z ) ) ), 600 );
	}

	const float SpawnX = -4900;

	static IEnumerable<Piece> Starter( Ground ground )
	{
		var kit = new Parts( ground );
		kit.Lay( PieceKind.Buggy, SpawnX + 60, -190, 0 );
		kit.Lay( PieceKind.Boombox, SpawnX + 130, 200, 215 );
		void Along( Trail trail, float at, int count, PieceKind kind = PieceKind.BoostStrip )
		{
			for ( int i = 0; i < count; i++ )
			{
				var (p, yaw) = trail.At( at + i * 106 );
				kit.Lay( kind, p.x, p.y, yaw );
			}
		}
		// Low route: speed at the top and between the bends.
		Along( Channel, 380, 1 );
		Along( Channel, 7000, 2 );

		// High route: along the bench, off the end and onto the banks.
		Along( Bench, 2300, 2 );
		Along( Bench, Bench.Length - 700, 3 );
		foreach ( int side in new[] { -60, 0, 60 } ) kit.Lay( PieceKind.JumpPad, RidgeX - 120, RidgeY + side, 0 );
		var fall = MathF.Atan( (RidgeTop - Basin - 20) / (RidgeEnd - RidgeX) ) * 180 / MathF.PI;
		void Banks( float from, int count, bool left )
		{
			// The face runs downhill with the ridge, so a rider keeps gaining speed. Sections meet end to end.
			var ahead = Rotation.FromPitch( fall );
			var turn = ahead * Rotation.FromYaw( left ? 90 : -90 );
			var step = ahead.Forward * 400;
			float y = RidgeY + (left ? 150 : -150);
			var at = new Vector3( from + step.x / 2, y, RidgeZ( from + step.x / 2 ) );
			for ( int i = 0; i < count; i++ ) kit.Add( PieceKind.SurfBank, at + step * i, turn );
		}
		Banks( RidgeX + 260, 5, true );
		Banks( RidgeX + 2560, 4, false );

		// Climb back: a strip whenever the last one has worn off.
		foreach ( float at in new[] { 4600f, 6900, 9200 } ) Along( Back, at, 1 );
		// Drop-in between terraces for building ideas: a ramp, a pad and a landing deck.
		kit.Strips( -2350, -2800, 0, 2 );
		foreach ( int side in new[] { -50, 50 } ) kit.Add( PieceKind.LongRamp, new( -2025, -2800 + side, 700 ) );
		var deck = kit.Platform( -1950, -2900, 1, 1, 700, 775 );
		kit.Add( PieceKind.JumpPad, new( -1920, -2800, 775 ), 0, deck[0] );
		return kit.List;
	}

	static Vector3[] Walk( Trail t, float from, float to )
	{
		var list = new List<Vector3>();
		for ( float d = from; d < to; d += 150 ) list.Add( t.At( d ).Point );
		list.Add( t.At( to ).Point );
		return list.ToArray();
	}

	static Route[] Routes( Ground ground ) => new[]
	{
		new Route( "Low route", Walk( Channel, 100, Channel.Length ) ),
		new Route( "High route", Walk( Bench, 100, Bench.Length ).Append( new Vector3( RidgeX + 260, RidgeY + 110, RidgeTop ) ).Append( new Vector3( RidgeX + 2300, RidgeY, 500 ) )
			.Append( new Vector3( RidgeEnd + 500, RidgeY, Basin ) ).ToArray(), true ),
		new Route( "Way back", Walk( Back, 0, Back.Length ) )
	};

	static IEnumerable<SceneryItem> Plant( Ground ground )
	{
		var grove = new Planter( Look, ground, 6307, ( x, y ) => Coast( x, y ) > -120 || y < 3500 && Coast( x, y ) < -560 );
		grove.Plant( "harbor_beacon", 5900, 4900, 1, 230, 230, true );
		// Work lights mark the edges of the channel and the way back.
		for ( int i = 0; i < 16; i++ )
		{
			var (p, yaw) = Channel.At( 700 + i * 560 );
			var side = Rotation.FromYaw( yaw ).Left * (i % 2 == 0 ? 640 : -640);
			grove.Plant( "work_lamp", p.x + side.x, p.y + side.y, 1, yaw + (i % 2 == 0 ? -90 : 90), 0 );
		}
		for ( int i = 0; i < 13; i++ )
		{
			var (p, yaw) = Back.At( 900 + i * 1080 );
			var side = Rotation.FromYaw( yaw ).Left * -330;
			grove.Plant( "work_lamp", p.x + side.x, p.y + side.y, 1, yaw + 90, 0 );
		}
		for ( int i = 0; i < 74; i++ ) grove.Stand( grove.Dice.Range( -6500, 6400 ), grove.Dice.Range( 3750, 5900 ), 380, 5 + grove.Dice.Pick( 4 ), grove.Dice.Pick( 5 ) == 0, 2 );
		// A thin green belt along the quay.
		for ( int i = 0; i < 70; i++ )
		{
			float t = grove.Dice.Range( -1, 1 );
			var (x, y) = grove.Dice.Pick( 3 ) switch { 0 => (-6600f, t * 5600), 1 => (6600f, t * 5600), _ => (t * 6300, -5950f) };
			grove.Stand( x, y, 260, 2 + grove.Dice.Pick( 3 ), grove.Dice.Pick( 3 ) == 0, 2 );
		}
		grove.Float( "coastal_freighter", 9300, -1800, 84 );
		foreach ( var (x, y) in new[] { (7900f, 1600f), (7900, -3900), (2300, -7300), (-2700, -7300) } ) grove.Float( "bell_buoy", x, y, x );
		return grove.List;
	}

	static Marking[] Lines()
	{
		var list = new List<Marking>();
		var amber = new Color32( 208, 146, 58, 255 );
		for ( float d = 500; d < Back.Length - 300; d += 300 )
		{
			var (p, yaw) = Back.At( d );
			list.Add( new( new( p.x, p.y ), new( 60, 6 ), yaw, Paint.Ivory ) );
		}
		// Amber edge at the lip of the bench, so the drop reads from far away.
		for ( int i = -4; i <= 4; i++ ) list.Add( new( new( RidgeX - 66, RidgeY + i * 48 ), new( 18, 15 ), 0, amber ) );
		for ( int i = -3; i <= 3; i++ ) list.Add( new( new( SpawnX + 330, i * 60 ), new( 60, 14 ), 0, Paint.Ivory ) );
		return list.ToArray();
	}

	public static WorldLook Look { get; } = new()
	{
		Preset = new()
		{
			Key = "spillway", Name = "Spillway", Line = "High road or low road", Cells = 160, Height = Height, Water = Water, KillZ = -300,
			Spawn = new( SpawnX, 0, Top + 1 ), Starter = Starter, Plant = Plant
		},
		Ground = Concrete,
		Coats = new Coat[]
		{
			new( OnChannel, ( p, n ) => Paint.Slabs( p, new( 170, 161, 137, 255 ), 300 ) ),
			new( OnRoad, ( p, n ) => Paint.Slabs( p, new( 88, 106, 116, 255 ), 500 ) )
		},
		Markings = Lines(), Routes = Routes, Islands = .3f,
		Menu = new( new( -300, 500, 330 ), 5000, 1150, -24, 60 ),
		Overview = new( new( -300, 0, 250 ), 9900, 4700, -32, 58 ),
		Sky = new() { Horizon = new( 230, 188, 138, 255 ), Low = new( 138, 180, 188, 255 ), Mid = new( 88, 152, 186, 255 ), Sun = Rotation.From( 38, 142, 0 ), Light = new Color( 1, .81f, .59f ) * 1.5f }
	};
}
