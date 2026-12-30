using Overshoot;
public static class MoveChecks
{
	const float Dt = .02f;
	static readonly Vector3 Flat = Vector3.Up;
	/// <summary>A surface that climbs along +X at this angle. Negative descends.</summary>
	static Vector3 Hill( float degrees ) => Rotation.FromPitch( -degrees ).Up;
	static Vector3 Ahead( float speed ) => new( speed, 0, 0 );

	public static void Run( Check c )
	{
		Rules( c );
		Coasting( c );
		Course( c );
		Ramps( c );
	}

	static void Rules( Check c )
	{
		var wish = Ahead( 320 );
		float F( float speed, Vector3 keys, Vector3 n, bool slide = false, float grace = 0 ) => Ride.Friction( Ahead( speed ), n, keys, slide, grace );
		c.Near( F( 320, wish, Flat ), 4, .001f, "full grip at sprint speed" );
		c.Near( F( 900, wish, Flat ), .6f, .001f, "glide when fast" );
		float last = 5;
		for ( int s = 300; s <= 900; s += 20 )
		{
			float f = F( s, wish, Flat );
			c.That( f <= last, $"friction only falls with speed at {s}" );
			last = f;
		}
		c.Near( F( 900, Vector3.Zero, Flat ), 4, 0, "no keys stops quickly" );
		c.Near( F( 900, -wish, Flat ), 4, 0, "steering against travel brakes" );
		c.Near( F( 900, -wish, Flat, true, .2f ), 4, 0, "braking wins over a slide and the grace" );
		c.Near( F( 900, wish, Flat, false, .1f ), 0, 0, "landing grace" );
		c.Near( F( 250, Vector3.Zero, Flat, false, .1f ), 4, 0, "a careful landing without keys still stops" );
		c.That( F( 400, Vector3.Zero, Flat, true ) < .3f, "crouch slide" );
		c.That( F( 900, wish, Hill( -26.6f ) ) < .25f, "less friction downhill" );

		// Landing
		c.Near( Ride.Land( new Vector3( 700, 40, -900 ), Flat ).x, 700, .01f, "flat landing keeps speed" );
		c.Near( Ride.Land( new Vector3( 700, 40, -900 ), Flat ).y, 40, .01f, "flat landing keeps sideways speed" );
		c.That( Ride.Land( new Vector3( 300, 0, -700 ), Hill( -26.6f ) ).x > 500, "a downslope turns the fall into speed" );
		c.That( Ride.Land( new Vector3( 0, 0, -700 ), Hill( -40 ) ).x > 300, "so does a straight drop on a bank" );
		var away = new Vector3( 300, 0, 200 );
		c.That( Ride.Clip( away, Flat ) == away, "moving away is not clipped" );

		// Slopes
		c.That( Ride.Slope( Ahead( 600 ), Hill( -20 ), 1, Dt ).x > 600, "downhill gains" );
		c.That( Ride.Slope( Ahead( 600 ), Hill( 20 ), 1, Dt ).x < 600, "uphill loses" );
		c.That( Ride.Slope( Ahead( 600 ), Flat, 1, Dt ) == Ahead( 600 ), "level ground does nothing" );
		c.Near( Ride.Grade( Ahead( 500 ), Hill( 45 ) ), 1, .001f, "grade" );
		var on = Ride.Follow( Ahead( 1000 ), Flat, Hill( 26.565f ), 1 );
		c.Near( Ride.Surface( on, Hill( 26.565f ) ).Length, 1000, .1f, "a ramp bends the path and keeps the speed" );
		c.Near( Ride.Follow( on, Hill( 26.565f ), Flat, 1 ).x, 1000, .1f, "and gives it all back on top" );
		var bank = Rotation.FromRoll( 30 ).Up;
		c.Near( Ride.Surface( Ride.Follow( new Vector3( 600, 300, 0 ), Flat, bank, 1 ), bank ).Length, new Vector3( 600, 300, 0 ).Length, .1f, "a side bank keeps the speed too" );

		// Seams: coplanar joints with slightly different normals.
		var v = Ahead( 900 );
		var normal = Flat;
		for ( int i = 0; i < 200; i++ )
		{
			var next = i % 2 == 0 ? new Vector3( .01f, .004f, 1 ).Normal : Flat;
			v = Ride.Follow( v, normal, next, 1 );
			normal = next;
		}
		c.That( v.x > 895 && MathF.Abs( v.y ) < 5, $"two hundred seams cost nothing {v}" );
		c.That( Ride.Lost( Ahead( 900 ), Ahead( 300 ) ) && !Ride.Lost( Ahead( 900 ), Ahead( 890 ) ) && !Ride.Lost( Ahead( 80 ), Vector3.Zero ), "lost speed test" );

		// Steering turns without adding speed.
		var turned = Ahead( 900 );
		for ( int i = 0; i < 25; i++ )
		{
			float before = turned.Length;
			turned = Ride.Steer( turned, new Vector3( 0, 320, 0 ), 1, Dt );
			turned = Ride.Hold( Ride.Native( turned, new Vector3( 0, 320, 0 ), true, .6f, Dt ), before );
		}
		c.That( turned.Length <= 900.1f && turned.Length > 600 && turned.y > turned.x, $"carves without free speed {turned}" );
		c.That( Ride.Steer( Ahead( 900 ), Ahead( -320 ), 1, Dt ) == Ahead( 900 ), "back is a brake, not a turn" );

		// Lift-off
		var up = Ride.Launch( Ahead( 700 ), Flat, Hill( 26.565f ) );
		c.Near( up.Length, 700, .1f, "launch keeps the speed" );
		c.Near( up.z / up.x, .5f, .001f, "along the ramp" );
		c.That( Ride.Leaves( up, 0, -1000, Dt ), "fast lip launches" );
		c.That( !Ride.Leaves( up, 0, 0, Dt ), "a deck at the top does not" );
		c.That( !Ride.Leaves( up, up.z * Dt, up.z * Dt + 20, Dt ), "not while the ramp still climbs" );
		c.That( !Ride.Leaves( Ride.Launch( Ahead( 320 ), Flat, Hill( 26.565f ) ), 0, -1000, Dt ), "a slow lip does nothing" );
		c.That( !Ride.Leaves( Ride.Launch( Ahead( 700 ), Flat, Hill( 5 ) ), 0, -1000, Dt ), "nor does a gentle rise" );
		c.Near( Ride.JumpLift( Ahead( 320 ), Hill( 26.565f ) ), 0, .01f, "ordinary jumps are unchanged" );
		c.Near( Ride.JumpLift( Ahead( 800 ), Hill( 26.565f ) ), 400, .5f, "a jump on a climb keeps the climb" );

		// The airborne pose spreads the arms outwards.
		c.That( (Rotation.FromRoll( 24 ) * Vector3.Down).y > 0, "positive roll swings an arm to the left" );
		c.That( (Rotation.FromPitch( -30 ) * Vector3.Down).x > 0, "negative pitch swings a limb forward" );
	}

	/// <summary>One grounded step on an endless slope, as the component and the stock controller do it.</summary>
	static Vector3 Roll( ref RideState state, Vector3 v, Vector3 normal, Vector3 wish, bool crouch )
	{
		float before = v.Length;
		v = Ride.Ground( ref state, v, normal, wish, crouch, Dt, out float friction );
		float shaped = v.Length;
		return Ride.Hold( Ride.Native( v, wish, true, friction, Dt ), MathF.Max( shaped, MathF.Min( before, Ride.Run ) ) );
	}

	static float After( float speed, float angle, float seconds, float wish, bool crouch = false )
	{
		var state = RideState.Fresh;
		state.Normal = Hill( angle );
		var v = Ahead( speed );
		for ( float t = 0; t < seconds; t += Dt ) v = Roll( ref state, v, Hill( angle ), Ahead( wish ), crouch );
		return v.x;
	}

	static void Coasting( Check c )
	{
		c.Near( After( 0, 0, 1, 320 ), 320, 1, "sprint settles at run speed" );
		c.Near( After( 320, 15, 2, 320 ), 320, 5, "sprinting uphill holds" );
		c.That( After( 900, 0, .5f, 320 ) > 620, $"fast ground coasts {After( 900, 0, .5f, 320 )}" );
		c.That( After( 900, 0, 1, 0 ) < 30, $"letting go stops {After( 900, 0, 1, 0 )}" );
		c.That( After( 900, 0, 1, -320 ) < 0, "holding back stops and reverses" );
		c.That( After( 900, 0, 1, 90, true ) > 680, $"a slide goes further {After( 900, 0, 1, 90, true )}" );
		float down = After( 600, -26.6f, 1, 320 ), slide = After( 600, -26.6f, 1, 90, true );
		c.That( down > 700, $"running down a wedge line gains {down}" );
		c.That( slide > 700, $"so does sliding {slide}" );
		c.That( After( 100, -26.6f, 1, 0, true ) > 250, "a crouch on a slope picks up speed" );
		c.That( After( 700, 26.6f, .5f, 320 ) < 480, $"a climb costs speed {After( 700, 26.6f, .5f, 320 )}" );
	}

	/// <summary>Runs along +X over a height profile with the real pads and the same order of work as RiderMove.</summary>
	sealed class Runner
	{
		public Vector3 Feet, V;
		public bool Grounded = true;
		public RideState State = RideState.Fresh;
		public readonly List<(PieceKind Kind, float Speed)> Hits = new();
		public float TookOff = float.NaN, Peak, Air;
		public Vector3 Off;
		readonly PadLatch latch = new();
		readonly Func<float, float> height;
		readonly Course course;
		static readonly Vector3 Half = new( 8, 8, 36 );

		public Runner( Course course, Func<float, float> height, Vector3 feet, float speed )
		{
			(this.course, this.height, Feet, V) = (course, height, feet, Ahead( speed ));
		}

		float Floor( float x ) => MathF.Max( height( x - 8 ), height( x + 8 ) );

		Vector3 Normal()
		{
			// The box rests on its leading edge going up and on its trailing edge going down.
			float x = Feet.x, lead = height( x + 8 ), trail = height( x - 8 );
			float at = lead >= trail ? x + 8 : x - 8;
			float rise = height( at ) - height( at - 1 );
			return MathF.Abs( rise ) > 1.2f ? Vector3.Up : new Vector3( -rise, 0, 1 ).Normal;
		}

		public void Step( Vector3 wish )
		{
			var from = Feet;
			// Stock controller and physics
			if ( Grounded )
			{
				var next = Feet + V.WithZ( 0 ) * Dt;
				float floor = Floor( next.x );
				if ( floor >= Feet.z - 18 ) Feet = next.WithZ( floor );
				else
				{
					Grounded = false;
					Feet = next;
				}
			}
			else
			{
				V += Vector3.Down * (Ride.Gravity * Dt);
				Feet += V * Dt;
				Air += Dt;
				if ( Feet.z <= Floor( Feet.x ) && V.z < 140 )
				{
					Feet = Feet.WithZ( Floor( Feet.x ) );
					Grounded = true;
					V = Ride.Land( V, Normal() );
					State.Normal = Normal();
					State.Grace = .1f;
				}
			}

			// RiderMove
			var normal = Grounded ? Normal() : Vector3.Up;
			float friction = 0;
			bool grounded = Grounded;
			if ( Grounded ) V = Ride.Ground( ref State, V, normal, wish, false, Dt, out friction );
			var real = Grounded ? Ride.Surface( V, normal ) : V;
			bool launched = false;
			if ( latch.Step( course, from + Vector3.Up * 36, Feet + Vector3.Up * 36, Rotation.Identity, Half, Dt, ref real, out var kind ) )
			{
				State.Grace = Ride.GraceLong;
				launched = Pads.Launches( kind );
				V = launched || !Grounded ? real : real.WithZ( 0 );
				Hits.Add( (kind, V.WithZ( 0 ).Length) );
			}
			if ( Grounded && !launched )
			{
				var climb = Ride.Lip( State );
				var launch = Ride.Launch( V, normal, climb );
				float near = 8 + launch.x * Dt;
				if ( climb.z < .999f && Ride.Leaves( launch, height( Feet.x + near ) - Feet.z, height( Feet.x + near + 40 ) - Feet.z, Dt ) )
				{
					V = launch;
					launched = true;
				}
			}
			if ( launched ) Grounded = false;
			if ( Grounded )
			{
				float before = V.Length;
				V = Ride.Hold( Ride.Native( V, wish, true, friction, Dt ), before );
			}
			if ( grounded && !Grounded )
			{
				TookOff = Feet.x;
				Off = V;
				Air = 0;
			}
			Peak = MathF.Max( Peak, Feet.z );
		}
	}

	static Piece Put( int id, PieceKind kind, float x, float z ) => new( id, kind, new Vector3( x, 0, z ), Rotation.Identity );

	static void Course( Check c )
	{
		// The line from the brief: three strips in a row, then long ramps, then a jump pad on the deck above.
		var course = new Course( new WorldPreset { Key = "line", Cells = 80, Water = null } );
		course.Apply( new Change { Added = new[]
		{
			Put( 1, PieceKind.BoostStrip, 100, 0 ), Put( 2, PieceKind.BoostStrip, 300, 0 ), Put( 3, PieceKind.BoostStrip, 500, 0 ),
			Put( 4, PieceKind.LongRamp, 675, 0 ), Put( 5, PieceKind.Deck, 850, 50 ), Put( 6, PieceKind.JumpPad, 900, 75 )
		} } );
		float Height( float x ) => x < 600 ? 0 : x < 750 ? (x - 600) / 2 : x < 950 ? 75 : 0;
		var run = new Runner( course, Height, new Vector3( -100, 0, 0 ), 320 );
		for ( int i = 0; i < 400 && !(run.Hits.Count >= 4 && run.Grounded); i++ ) run.Step( Ahead( 320 ) );
		foreach ( var hit in run.Hits ) c.Note( $"{hit.Kind} {hit.Speed:0} in/s" );
		float distance = run.Feet.x - run.TookOff;
		c.Note( $"flight {distance:0} in, {run.Air:0.00} s, top {run.Peak:0} in, landed at {run.V.x:0} in/s" );
		c.That( run.Hits.Count == 4 && run.Hits[3].Kind == PieceKind.JumpPad, $"every plate fires once: {run.Hits.Count}" );
		if ( run.Hits.Count < 4 ) return;
		c.That( run.Hits[0].Speed < run.Hits[1].Speed && run.Hits[1].Speed < run.Hits[2].Speed, "each strip is faster than the last" );
		c.That( run.Hits[2].Speed > 900, "three strips add up" );
		c.That( run.Hits[3].Speed > run.Hits[2].Speed * .75f, "the ramp and deck keep most of it" );
		c.That( distance is > 1200 and < 2600, $"flight distance {distance}" );
		c.That( run.Peak is > 250 and < 420, $"flight height {run.Peak}" );
		c.That( run.V.x > run.Hits[3].Speed - 5, "flat landing after the flight costs nothing" );
	}

	static void Ramps( Check c )
	{
		var empty = new Course( new WorldPreset { Key = "empty", Cells = 80, Water = null } );
		// A long ramp with nothing behind it.
		float Height( float x ) => x < 0 ? 0 : x < 150 ? x / 2 : 0;
		Runner Go( Func<float, float> height, float from, float speed, float wish = 320 )
		{
			var run = new Runner( empty, height, new Vector3( from, 0, height( from ) ), speed );
			for ( int i = 0; i < 250 && !(run.Air > 0 && run.Grounded); i++ ) run.Step( Ahead( wish ) );
			return run;
		}
		foreach ( float speed in new[] { 700f, 1000f, 1600f } )
		{
			var fast = Go( Height, -30, speed );
			c.Note( $"ramp at {speed:0}: leaves at {fast.TookOff:0} with {fast.Off.x:0} forward {fast.Off.z:0} up, top {fast.Peak:0}, lands {fast.Feet.x:0}" );
			c.That( fast.TookOff is > 100 and < 200, $"takes off at the lip {fast.TookOff}" );
			c.Near( fast.Off.z / fast.Off.x, .5f, .02f, "with the ramp's own angle" );
			c.That( fast.Peak > 100, "and really flies" );
		}
		var slow = Go( Height, -30, 200, 200 );
		c.That( slow.Peak < 76, $"a slow lip just drops {slow.Peak}" );
		// Up a wedge line onto a level deck, then along it.
		var deck = Go( x => x < 0 ? 0 : x < 150 ? x / 2 : 75, -30, 1000 );
		c.That( deck.Air == 0 && deck.Peak < 75.1f, "a ramp onto a deck stays on the deck" );
		// Drop from a deck onto a long descent.
		var drop = Go( x => x < 0 ? 300 : MathF.Max( 0, 150 - x / 2 ), -20, 320 );
		c.That( drop.V.x > 420, $"falling onto a descent gains speed {drop.V.x}" );
	}
}
