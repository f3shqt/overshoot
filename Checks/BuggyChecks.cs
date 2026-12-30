using Overshoot;

/// <summary>The course as plain geometry: rays and swept boxes against the same hulls and ground the game uses.</summary>
public sealed class HullRoad : IRoad
{
	sealed class Hull
	{
		public Vector3[] Points;
		public Vector3[] Faces, Edges;
		public BBox Box;
	}
	readonly Course course;
	readonly Dictionary<Piece, Hull[]> cache = new();
	public HullRoad( Course course ) => this.course = course;

	static Hull Make( Vector3[] p )
	{
		var faces = new List<Vector3>();
		var edges = new List<Vector3>();
		static void Add( List<Vector3> list, Vector3 v, bool signed )
		{
			if ( v.LengthSquared < 1e-6f ) return;
			v = v.Normal;
			foreach ( var o in list ) if ( (signed ? Vector3.Dot( o, v ) : MathF.Abs( Vector3.Dot( o, v ) )) > .99999f ) return;
			list.Add( v );
		}
		for ( int i = 0; i < p.Length; i++ )
			for ( int j = i + 1; j < p.Length; j++ )
				for ( int k = j + 1; k < p.Length; k++ )
				{
					var n = Vector3.Cross( p[j] - p[i], p[k] - p[i] );
					if ( n.LengthSquared < 1e-3f ) continue;
					n = n.Normal;
					bool above = p.Any( q => Vector3.Dot( n, q - p[i] ) > .02f ), below = p.Any( q => Vector3.Dot( n, q - p[i] ) < -.02f );
					if ( above && below ) continue;
					if ( !above ) Add( faces, n, true );
					if ( !below ) Add( faces, -n, true );
					Add( edges, p[j] - p[i], false );
					Add( edges, p[k] - p[i], false );
					Add( edges, p[k] - p[j], false );
				}
		return new Hull { Points = p, Faces = faces.ToArray(), Edges = edges.ToArray(), Box = BBox.FromPoints( p ) };
	}

	IEnumerable<Hull> Near( BBox area )
	{
		foreach ( var piece in course.Near( area ) )
		{
			if ( piece.Info.Pad || piece.Kind == PieceKind.Buggy ) continue;
			if ( !cache.TryGetValue( piece, out var hulls ) )
				cache[piece] = hulls = piece.Info.Hulls.Select( h => Make( Solids.World( h, piece.Pose ) ) ).ToArray();
			foreach ( var h in hulls ) if ( Solids.Touch( h.Box, area ) ) yield return h;
		}
	}

	public bool Probe( Vector3 top, float depth, out RoadHit hit )
	{
		hit = default;
		float best = -1;
		if ( course.Ground.Solid( top ) )
		{
			float z = course.Ground.Sample( top.x, top.y, out var n );
			if ( z <= top.z && z >= top.z - depth ) { hit = new( z, n ); best = z; }
		}
		foreach ( var h in Near( new BBox( top - Vector3.Up * depth, top ) ) )
		{
			float enter = 0, exit = depth;
			var normal = Vector3.Zero;
			bool miss = false;
			foreach ( var n in h.Faces )
			{
				float d = Vector3.Dot( n, top - h.Points.MaxBy( p => Vector3.Dot( p, n ) ) ), v = -n.z;
				if ( MathF.Abs( v ) < 1e-6f ) { if ( d > 0 ) miss = true; continue; }
				float t = -d / v;
				if ( v < 0 ) { if ( t > enter ) { enter = t; normal = n; } }
				else exit = MathF.Min( exit, t );
			}
			if ( miss || enter > exit ) continue;
			if ( normal == Vector3.Zero ) { hit = default; return false; }
			if ( best < -1e6f || normal != Vector3.Zero && (hit.Normal == Vector3.Zero || top.z - enter > hit.Height) ) { hit = new( top.z - enter, normal ); best = 0; }
		}
		return hit.Normal != Vector3.Zero;
	}

	public bool Sweep( Vector3 from, Vector3 to, Rotation pose, Vector3 half, out WallHit hit )
	{
		hit = default;
		var axes = new[] { pose.Forward, pose.Left, pose.Up };
		var move = to - from;
		var reach = new Vector3( half.Length );
		var area = new BBox( Vector3.Min( from, to ) - reach, Vector3.Max( from, to ) + reach );
		float first = 2;
		var result = default( WallHit );
		void Test( Hull h )
		{
			float enter = -1e9f, exit = 1e9f, shallow = 1e9f;
			Vector3 normal = Vector3.Zero, way = Vector3.Up;
			bool Axis( Vector3 a )
			{
				float low = float.MaxValue, high = float.MinValue;
				foreach ( var p in h.Points ) { float d = Vector3.Dot( p, a ); low = MathF.Min( low, d ); high = MathF.Max( high, d ); }
				float r = MathF.Abs( Vector3.Dot( axes[0], a ) ) * half.x + MathF.Abs( Vector3.Dot( axes[1], a ) ) * half.y + MathF.Abs( Vector3.Dot( axes[2], a ) ) * half.z;
				float c = Vector3.Dot( from, a ), v = Vector3.Dot( move, a );
				low -= r;
				high += r;
				float deep = MathF.Min( c - low, high - c );
				if ( deep < shallow ) { shallow = deep; way = c - low < high - c ? -a : a; }
				if ( MathF.Abs( v ) < 1e-7f ) return c > low + 1e-3f && c < high - 1e-3f;
				float t0 = (low - c) / v, t1 = (high - c) / v;
				if ( t0 > t1 ) (t0, t1) = (t1, t0);
				if ( t0 > enter ) { enter = t0; normal = v > 0 ? -a : a; }
				exit = MathF.Min( exit, t1 );
				return enter < exit;
			}
			foreach ( var a in h.Faces ) if ( !Axis( a ) ) return;
			foreach ( var a in axes ) if ( !Axis( a ) ) return;
			foreach ( var a in axes ) foreach ( var e in h.Edges )
			{
				var n = Vector3.Cross( a, e );
				if ( n.LengthSquared > 1e-4f && !Axis( n.Normal ) ) return;
			}
			if ( exit <= 1e-5f || enter > 1 ) return;
			if ( shallow > 1e-3f ) { if ( first > -1 ) { first = -1; result = new( 0, way, true ); } }
			else if ( enter >= -1e-3f && enter < first ) { first = MathF.Max( 0, enter ); result = new( first, normal, false ); }
		}
		foreach ( var h in Near( area ) ) Test( h );
		var g = course.Ground;
		int x0 = (int)MathF.Floor( (area.Mins.x + g.Extent) / Ground.Cell ), x1 = (int)MathF.Floor( (area.Maxs.x + g.Extent) / Ground.Cell );
		int y0 = (int)MathF.Floor( (area.Mins.y + g.Extent) / Ground.Cell ), y1 = (int)MathF.Floor( (area.Maxs.y + g.Extent) / Ground.Cell );
		for ( int x = x0; x <= x1; x++ )
			for ( int y = y0; y <= y1; y++ )
			{
				if ( !g.Solid( x, y ) ) continue;
				Vector3 P( int i, int j ) => new( g.X( x + i ), g.X( y + j ), g.Height( x + i, y + j ) );
				var (a, b, c, d) = (P( 0, 0 ), P( 1, 0 ), P( 1, 1 ), P( 0, 1 ));
				if ( MathF.Max( MathF.Max( a.z, b.z ), MathF.Max( c.z, d.z ) ) < area.Mins.z ) continue;
				Test( Make( new[] { a, b, c } ) );
				Test( Make( new[] { a, c, d } ) );
			}
		hit = result;
		return first <= 1;
	}
}

public static class BuggyChecks
{
	sealed class Ride
	{
		public Course Course;
		public HullRoad Road;
		public BuggyMotion Car;
		public List<PieceKind> Pads = new();
		public float Peak, High, Time, LongestHop, Drop, Tilt = 1;
		public bool Fine = true;
		float hop;

		public Ride( WorldPreset world, params Piece[] pieces )
		{
			Course = new Course( world );
			Course.Apply( Course.Number( new Change { Added = pieces }, 0 ) );
			Road = new HullRoad( Course );
			Car = new BuggyMotion { Road = Road, Course = Course };
			Car.Fired = Pads.Add;
			Car.Landed = fall => Drop = MathF.Max( Drop, fall );
		}

		public Ride At( float x, float y, float z, float yaw = 0, Vector3 v = default )
		{
			Car.Place( new Vector3( x, y, z ), yaw, v );
			return this;
		}

		public void Run( float seconds, float hz, Func<float, (float Gas, float Turn, bool Hand)> drive, Func<bool> stop = null )
		{
			for ( int i = 0; i < (int)(seconds * hz); i++ )
			{
				var (gas, turn, hand) = drive( Time );
				Car.Tick( gas, turn, hand, 1 / hz );
				Time += 1 / hz;
				var p = Car.Position;
				var pose = Car.Body.Rotation;
				Fine &= p.IsFinite && Car.Velocity.IsFinite && float.IsFinite( pose.x + pose.y + pose.z + pose.w );
				if ( !Fine ) return;
				Tilt = MathF.Min( Tilt, MathF.Min( Car.Rotation.Up.z, pose.Up.z ) );
				Peak = MathF.Max( Peak, Car.Velocity.Length );
				High = MathF.Max( High, p.z );
				hop = Car.Airborne ? hop + 1 / hz : 0;
				LongestHop = MathF.Max( LongestHop, hop );
				if ( stop?.Invoke() == true ) return;
			}
		}
	}

	static readonly float[] Rates = { 30, 50, 144 };
	static WorldPreset Flat( int cells = 200, Func<float, float, float> height = null ) =>
		new() { Key = "test", Cells = cells, Water = null, Height = height ?? (( x, y ) => 0) };
	static Piece At( int id, PieceKind kind, float x, float y, float z, float yaw = 0, float pitch = 0, int mount = 0 ) =>
		new( id, kind, new Vector3( x, y, z ), Rotation.FromYaw( yaw ) * Rotation.FromPitch( -pitch ), mount );
	static (float, float, bool) Go( float t ) => (1, 0, false);

	static void Across( Check c, string what, float tolerance, Func<float, (Ride Ride, float Value)> run, Action<Ride, float> each )
	{
		var values = new List<float>();
		foreach ( float hz in Rates )
		{
			var (ride, value) = run( hz );
			values.Add( value );
			c.That( ride.Fine, $"{what} stays finite at {hz} Hz" );
			c.That( ride.Tilt > .3f, $"{what} stays upright at {hz} Hz: {ride.Tilt}" );
			c.That( ride.Car.Trapped < .5f, $"{what} is not trapped at {hz} Hz" );
			each?.Invoke( ride, hz );
		}
		c.That( values.Max() - values.Min() <= tolerance, $"{what} is the same at every rate: {string.Join( ", ", values )}" );
		c.Note( $"{what}: {string.Join( ", ", values.Select( v => v.ToString( "0.0" ) ) )}" );
	}

	public static void Run( Check c )
	{
		Art( c );
		var level = Flat();

		// Top speed, launch and stopping distance.
		Across( c, "speed after a minute flat out", 3, hz =>
		{
			var r = new Ride( level ).At( -9000, 0, 0 );
			float reach = 0;
			r.Run( 60, hz, t => (1, 0, false), () => { if ( reach == 0 && r.Car.Velocity.Length > 500 ) reach = r.Time; return r.Car.Position.x > 9000; } );
			c.That( reach is > .6f and < 1.8f, $"brisk launch: 500 in/s after {reach} s" );
			c.That( r.LongestHop < .2f, $"flat ground never throws it: {r.LongestHop}" );
			return (r, r.Car.Velocity.Length);
		}, ( r, hz ) => c.That( r.Car.Velocity.Length is > 660 and < 720, $"top speed {r.Car.Velocity.Length}" ) );
		Across( c, "stopping distance", 15, hz =>
		{
			var r = new Ride( level ).At( 0, 0, 0, 0, new Vector3( 700, 0, 0 ) );
			r.Run( .2f, hz, t => (0, 0, false) );
			float from = r.Car.Position.x;
			r.Run( 4, hz, t => (-1, 0, false), () => r.Car.Velocity.x <= 1 );
			return (r, r.Car.Position.x - from);
		}, null );

		// Steering winds on, recentres faster and lets go completely.
		Across( c, "wheel a quarter second after turning in", .03f, hz =>
		{
			var r = new Ride( level ).At( 0, 0, 0, 0, new Vector3( 300, 0, 0 ) );
			r.Run( .25f, hz, t => (1, 1, false) );
			float on = r.Car.Wheel;
			r.Run( 1, hz, t => (1, 1, false) );
			float full = r.Car.Wheel;
			r.Run( .25f, hz, t => (1, 0, false) );
			c.That( on < .85f && full > .97f && r.Car.Wheel < .1f, $"winds on {on}, holds {full}, recentres {r.Car.Wheel}" );
			r.Run( .6f, hz, t => (1, 0, false) );
			float yaw = r.Car.Yaw;
			r.Run( .5f, hz, t => (1, 0, false) );
			c.That( r.Car.Wheel == 0 && MathF.Abs( r.Car.Yaw - yaw ) < .01f, "runs straight once the wheel is back" );
			return (r, on);
		}, null );
		float TurnRate( float speed )
		{
			var r = new Ride( level ).At( 0, 0, 0, 0, new Vector3( speed, 0, 0 ) );
			r.Run( 1, 50, t => (speed > 700 ? 1 : .5f, 1, false) );
			float a = r.Car.Yaw;
			r.Run( .1f, 50, t => (.5f, 1, false) );
			return (r.Car.Yaw - a) * 10;
		}
		c.That( TurnRate( 250 ) > TurnRate( 700 ) * 1.25f && TurnRate( 700 ) > TurnRate( 1800 ) * 1.4f, $"calmer at speed: {TurnRate( 250 )}, {TurnRate( 700 )}, {TurnRate( 1800 )} deg/s" );
		var back = new Ride( level ).At( 0, 0, 0 );
		back.Run( 2, 50, t => (-1, 1, false) );
		c.That( back.Car.Forward < -150 && back.Car.Yaw < -20, $"reversing with left held swings the tail left: {back.Car.Forward}, yaw {back.Car.Yaw}" );
		var skid = new Ride( level ).At( 0, 0, 0, 0, new Vector3( 650, 0, 0 ) );
		skid.Run( .6f, 50, t => (1, 1, false) );
		float slip = MathF.Abs( Vector3.Dot( skid.Car.Velocity.Normal, skid.Car.Rotation.Left ) );
		c.That( slip is > .04f and < .3f, $"slight drift: {slip}" );

		// A minute of weaving on each kind of ground.
		(float, float, bool) Weave( float t ) => (t % 9 < 7.5f ? 1 : -1, MathF.Sin( t * .9f ) > .3f ? 1 : MathF.Sin( t * .9f ) < -.5f ? -1 : 0, t % 13 > 12);
		var hills = Flat( 160, ( x, y ) => 60 * MathF.Sin( x / 420 ) * MathF.Cos( y / 390 ) + 9 * MathF.Sin( x / 90 + y / 130 ) );
		foreach ( float hz in Rates )
		{
			var r = new Ride( hills ).At( 0, 0, 200 );
			float under = 0;
			r.Run( 60, hz, Weave, () =>
			{
				if ( MathF.Abs( r.Car.Position.x ) > 7600 || MathF.Abs( r.Car.Position.y ) > 7600 ) return true;
				under = MathF.Max( under, r.Course.Ground.HeightAt( r.Car.Position ) - r.Car.Position.z );
				return false;
			} );
			c.That( r.Fine && r.Tilt > .3f && under < 8 && r.Car.Trapped < .5f, $"bumpy ground at {hz} Hz: under {under}, tilt {r.Tilt}" );
			c.That( r.Peak > 500, $"bumps do not eat the speed at {hz} Hz: {r.Peak}" );
		}

		// Ramps and hills.
		var climb = new List<Piece>();
		for ( int i = 0; i < 6; i++ ) climb.Add( At( -1 - i, PieceKind.LongRamp, 75 + i * 150, 0, i * 75 ) );
		Across( c, "height reached on six joined ramps from rest", 60, hz =>
		{
			var r = new Ride( level, climb.ToArray() ).At( -50, 0, 0 );
			r.Run( 6, hz, Go, () => r.Car.Position.x > 890 );
			c.That( r.Car.Position.z > 420 && r.LongestHop < .1f, $"climbs from rest without hopping at the seams at {hz} Hz: {r.Car.Position}, hop {r.LongestHop}" );
			r.Run( 1.5f, hz, Go );
			return (r, r.High);
		}, null );
		var slope = Flat( 200, ( x, y ) => Math.Clamp( x, 0, 1200 ) );
		foreach ( float hz in Rates )
		{
			var r = new Ride( slope ).At( -2200, 0, 0 );
			r.Run( 14, hz, Go, () => r.Car.Position.x > 1300 );
			c.That( r.Car.Position.x > 1250, $"climbs a 45 degree hill with a run-up at {hz} Hz: {r.Car.Position}" );
		}

		// Lips and seams.
		foreach ( float lip in new[] { 1f, 3, 6, 9, 12 } )
			Across( c, $"speed kept over {lip} inch lips", 6, hz =>
			{
				var steps = Enumerable.Range( 0, 5 ).Select( i => At( -1 - i, PieceKind.Deck, i * 500, 0, lip - 25 ) ).ToArray();
				var r = new Ride( level, steps ).At( -400, 0, 0, 0, new Vector3( 700, 0, 0 ) );
				r.Run( 5, hz, Go, () => r.Car.Position.x > 2300 );
				c.That( r.Car.Velocity.Length > 690 && r.LongestHop < .12f, $"{lip} inch lip at {hz} Hz: {r.Car.Velocity.Length}, hop {r.LongestHop}" );
				return (r, r.Car.Velocity.Length);
			}, null );

		// A 25 inch step is a wall, head-on and at a glance.
		foreach ( float hz in Rates )
		{
			var wall = Enumerable.Range( -6, 13 ).Select( i => At( -10 - i, PieceKind.HalfBlock, 400, i * 50, 0 ) ).ToArray();
			foreach ( float speed in new[] { 100f, 700, 2400 } )
			{
				var r = new Ride( level, wall ).At( 0, 0, 0, 0, new Vector3( speed, 0, 0 ) );
				float worst = 0;
				float rebound = 0;
				r.Run( 4, hz, t => (0, 0, false), () => { worst = MathF.Max( worst, r.Car.Position.x ); rebound = MathF.Min( rebound, r.Car.Velocity.x ); return false; } );
				c.That( worst < 375 - 37 && r.High < 5, $"a step stops it at {speed} in/s and {hz} Hz: x {worst}, z {r.High}" );
				if ( speed > 600 ) c.That( rebound < -40 && rebound > -200, $"slight rebound at {speed}: {rebound}" );
				r.Run( 3, hz, t => (-1, 0, false) );
				c.That( r.Car.Position.x < worst - 200, $"backs away from the wall at {hz} Hz: {r.Car.Position.x}" );
			}
			var side = Enumerable.Range( 0, 40 ).Select( i => At( -10 - i, PieceKind.Block, i * 50, 100, 0 ) ).ToArray();
			var s = new Ride( level, side ).At( -100, 20, 0, 18, Rotation.FromYaw( 18 ).Forward * 600 );
			s.Run( 2.2f, hz, Go );
			c.That( s.Car.Position.x > 900 && s.Car.Velocity.Length > 480 && s.Car.Position.y < 60, $"slides along a wall at {hz} Hz: {s.Car.Position} at {s.Car.Velocity.Length}" );
		}

		// A 50 inch drop, driven off fast and crept off slowly.
		foreach ( float speed in new[] { 40f, 200, 700 } )
			Across( c, $"rolling out of a 50 inch drop at {speed}", speed < 100 ? 45 : 5, hz =>
			{
				var r = new Ride( level, At( -1, PieceKind.Deck, 0, 0, 25 ) ).At( 0, 0, 50, 0, new Vector3( speed, 0, 0 ) );
				r.Run( 3, hz, t => (speed / 700, 0, false) );
				c.That( !r.Car.Airborne && MathF.Abs( r.Car.Position.z ) < 1 && r.Car.Position.x > 140, $"lands from {speed} at {hz} Hz: {r.Car.Position} {r.Car.Airborne}" );
				return (r, r.Car.Velocity.Length);
			}, null );
		var sideways = new Ride( level, At( -1, PieceKind.Deck, 0, 0, 25 ) ).At( -60, 94, 50, 4 );
		sideways.Run( 4, 50, t => (.3f, 0, false) );
		c.That( MathF.Abs( sideways.Car.Position.z ) < 1 && sideways.Car.Trapped == 0, $"slips off the side of a deck: {sideways.Car.Position}" );

		// Landings on slopes turn fall into speed.
		var down = Flat( 160, ( x, y ) => -x * .4f );
		var fall = new Ride( down ).At( 0, 0, 400, 0, new Vector3( 300, 0, 0 ) );
		fall.Run( 1.4f, 50, t => (0, 0, false), () => !fall.Car.Airborne );
		c.That( fall.Car.Velocity.Length > 480 && fall.Tilt > .7f, $"a downhill landing speeds it up: {fall.Car.Velocity.Length}" );
		var plunge = new Ride( level ).At( 0, 0, 2500, 0, new Vector3( 900, 0, 0 ) );
		plunge.Run( 4, 50, t => (0, 0, false), () => !plunge.Car.Airborne );
		c.That( !plunge.Car.Airborne && plunge.Car.Velocity.Length > 850, $"a long fall keeps forward speed: {plunge.Car.Velocity.Length}" );
		plunge.Run( 1, 50, t => (0, 0, false) );
		c.That( plunge.LongestHop < 3 && !plunge.Car.Airborne, "and does not bounce" );

		// Three strips, a long ramp and a jump pad.
		var line = new[]
		{
			At( -1, PieceKind.BoostStrip, 0, 0, 0 ), At( -2, PieceKind.BoostStrip, 250, 0, 0 ), At( -3, PieceKind.BoostStrip, 500, 0, 0 ),
			At( -4, PieceKind.LongRamp, 875, 0, 0 ), At( -5, PieceKind.Deck, 1050, 0, 50 ),
			At( -6, PieceKind.JumpPad, 875 + 30 * .8944f, 0, 37.5f + 30 * .4472f, 0, 26.565f, -4 )
		};
		Across( c, "landing point of the strip, ramp and pad line", 160, hz =>
		{
			var r = new Ride( level, line ).At( -500, 0, 0 );
			var speeds = new List<float>();
			int seen = 0;
			r.Run( 12, hz, Go, () =>
			{
				if ( r.Pads.Count > seen ) { seen = r.Pads.Count; speeds.Add( r.Car.Velocity.Length ); }
				return seen >= 4 && !r.Car.Airborne;
			} );
			c.That( string.Join( " ", r.Pads ) == "BoostStrip BoostStrip BoostStrip JumpPad", $"each plate fires once at {hz} Hz: {string.Join( " ", r.Pads )}" );
			c.That( speeds.Zip( speeds.Skip( 1 ) ).All( s => s.Second > s.First ), $"speed only climbs at {hz} Hz: {string.Join( ", ", speeds )}" );
			if ( hz == 50 ) c.Note( $"strip line speeds {string.Join( ", ", speeds )}, highest {r.High}" );
			float landed = r.Car.Position.x, pace = r.Car.Velocity.Length;
			c.That( landed > 2200 && pace > 800 && r.Tilt > .6f, $"long clean landing at {hz} Hz: x {landed}, {pace} in/s, tilt {r.Tilt}" );
			r.Run( .5f, hz, Go );
			c.That( !r.Car.Airborne && r.Car.Velocity.Length > pace - 80, $"drives on after it at {hz} Hz: {r.Car.Velocity.Length}" );
			return (r, landed);
		}, null );

		// Pads at the speed cap, straight into a tower.
		foreach ( float hz in Rates )
		{
			var tower = new List<Piece>();
			for ( int y = -3; y <= 3; y++ ) for ( int z = 0; z < 6; z++ ) tower.Add( At( -1 - tower.Count, PieceKind.Block, 1500, y * 50, z * 50 ) );
			tower.Add( At( -100, PieceKind.LaunchPad, 0, 0, 0 ) );
			var r = new Ride( level, tower.ToArray() ).At( -300, 0, 0, 0, new Vector3( 2350, 0, 0 ) );
			float worst = 0;
			r.Run( 3, hz, Go, () => { if ( r.Car.Position.z < 250 ) worst = MathF.Max( worst, r.Car.Position.x ); return false; } );
			c.That( r.Fine && worst < 1475 - 37 && r.Car.Trapped < .5f, $"no tunnelling at the cap at {hz} Hz: {worst}" );
		}

		// Banks and the banked turn.
		foreach ( float hz in Rates )
		{
			var r = new Ride( level, At( -1, PieceKind.BankedTurn, 0, 0, 0 ) ).At( -500, -90, 0, 0, new Vector3( 600, 0, 0 ) );
			r.Run( 3, hz, t => (1, r.Car.Position.x > -190 && r.Car.Yaw < 90 ? .62f : 0, false), () => r.Car.Position.y > 260 );
			c.That( r.Fine && r.Car.Position.y > 200 && r.Car.Velocity.Length > 480, $"rides the banked turn at {hz} Hz: {r.Car.Position} at {r.Car.Velocity.Length}, yaw {r.Car.Yaw}" );
			var bank = new Ride( level, Enumerable.Range( 0, 4 ).Select( i => At( -1 - i, PieceKind.SurfBank, 0, i * 400, 0 ) ).ToArray() )
				.At( 20, -150, 260, 90, new Vector3( 0, 600, 0 ) );
			bank.Run( 2, hz, Go );
			c.That( bank.Fine && bank.Tilt > .3f && bank.Car.Trapped < .3f && bank.Car.Velocity.Length > 400, $"drops on to a surf bank and carries on at {hz} Hz: {bank.Car.Position}, {bank.Car.Velocity.Length}" );
		}

		// Random obstacle courses. Nothing may trap, flip or launch it to space.
		var random = new Random( 7 );
		for ( int n = 0; n < 15; n++ )
		{
			var parts = new List<Piece>();
			var probe = new Course( level );
			for ( int i = 0; i < 70; i++ )
			{
				var kind = (PieceKind)random.Next( 0, 8 );
				var p = At( -1, kind, random.Next( -20, 21 ) * 50, random.Next( -20, 21 ) * 50, random.Next( 0, 4 ) == 0 ? 50 : 0, random.Next( 0, 4 ) * 90 );
				if ( probe.Check( new Change { Added = new[] { p } }, new[] { new BBox( new Vector3( -60, -60, 0 ), new Vector3( 60, 60, 80 ) ) } ) != null ) continue;
				probe.Apply( probe.Number( new Change { Added = new[] { p } }, 0 ) );
				parts.Add( p with { Id = -1 - parts.Count } );
			}
			float hz = Rates[n % 3];
			var r = new Ride( level, parts.ToArray() ).At( 0, 0, 0, random.Next( 360 ) );
			float stuck = 0, trapped = 0, buried = 0;
			var last = r.Car.Position;
			float seed = random.Next( 100 );
			r.Run( 60, hz, t =>
			{
				float phase = (t + seed) % 7;
				return (phase < 5 ? 1 : -1, MathF.Sin( (t + seed) * 1.7f ) > .2f ? 1 : MathF.Sin( (t + seed) * 1.7f ) < -.6f ? -1 : 0, false);
			}, () =>
			{
				trapped = MathF.Max( trapped, r.Car.Trapped );
				if ( !r.Car.Fits( r.Car.Position, r.Car.Rotation ) ) buried += 1 / hz;
				stuck = (r.Car.Position - last).Length < 15 ? stuck + 1 / hz : 0;
				if ( stuck == 0 ) last = r.Car.Position;
				return stuck > 9 || MathF.Abs( r.Car.Position.x ) > 9500 || MathF.Abs( r.Car.Position.y ) > 9500;
			} );
			if ( stuck >= 9 ) foreach ( var p in r.Course.Near( r.Car.Position, 90 ) ) c.Note( $"  beside {p.Kind} at {p.Position} yaw {p.Rotation.Yaw()}" );
			c.That( r.Fine && r.Tilt > .25f && stuck < 9 && trapped < 1 && buried < .2f && r.High < 900, $"obstacle course {n} at {hz} Hz: at {r.Car.Position} yaw {r.Car.Yaw}, stuck {stuck}, trapped {trapped}, inside {buried}, tilt {r.Tilt}, high {r.High}" );
		}
	}

	static void Art( Check c )
	{
		var whole = BuggyArt.Whole().Vertices;
		var box = BBox.FromPoints( whole.Select( v => v.Position ) );
		c.That( MathF.Abs( box.Size.x - 76 ) < 1.5f && MathF.Abs( box.Size.y - 44 ) < 1 && MathF.Abs( box.Size.z - 47 ) < 1 && MathF.Abs( box.Mins.z ) < .1f, $"keeps the size of the rover: {box.Mins} to {box.Maxs}" );
		c.That( whole.All( v => v.Position.IsFinite && MathF.Abs( v.Normal.Length - 1 ) < .01f ), "no empty triangles" );
		c.That( whole.Count / 3 < 4000, $"low poly: {whole.Count / 3} triangles" );
		c.Note( $"buggy mesh {whole.Count / 3} triangles, {box.Size}" );
		// Set BUGGY_OBJ to write the mesh for a look in Blender.
		var path = Environment.GetEnvironmentVariable( "BUGGY_OBJ" );
		if ( string.IsNullOrEmpty( path ) ) return;
		using var w = new System.IO.StreamWriter( path );
		foreach ( var v in whole ) w.WriteLine( FormattableString.Invariant( $"v {v.Position.x} {v.Position.y} {v.Position.z} {v.Color.r / 255f} {v.Color.g / 255f} {v.Color.b / 255f}" ) );
		for ( int i = 0; i < whole.Count; i += 3 ) w.WriteLine( $"f {i + 1} {i + 2} {i + 3}" );
	}
}
