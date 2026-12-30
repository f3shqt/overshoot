using System.IO;
using Overshoot;
/// <summary>The four worlds: same ground everywhere, safe spawns, clear lines, and rides that end on something solid.
/// Set WORLD_EXPORT to a folder to also write the geometry that the menu cards are rendered from.</summary>
public static class WorldChecks
{
	const float Dt = .02f;

	public static void Run( Check c )
	{
		c.That( Worlds.All.Select( w => w.Key ).SequenceEqual( new[] { "yard", "breakwater", "spillway", "cloudworks" } ), "four worlds in order" );
		c.That( Worlds.All.All( w => Worlds.Find( w.Key ) == w && w.Name.Length > 0 && w.Line.Length is > 0 and < 32 ), "names" );
		foreach ( var look in Worlds.Looks )
		{
			var world = look.Preset;
			var ground = world.CreateGround();
			var again = world.CreateGround();
			string name = world.Key;
			bool same = true, finite = true;
			for ( int y = 0; y <= ground.Cells; y++ )
				for ( int x = 0; x <= ground.Cells; x++ )
				{
					float h = ground.Height( x, y );
					finite &= float.IsFinite( h ) && h < Ground.MaxHeight;
					same &= h == again.Height( x, y ) && ground.Solid( x, y ) == again.Solid( x, y );
				}
			c.That( finite, $"{name}: finite ground" );
			c.That( same, $"{name}: two builds match" );

			var parts = world.Starter( ground ).ToArray();
			c.That( parts.Length <= Change.MaxPieces && parts.All( p => p.Id < 0 ), $"{name}: {parts.Length} starter parts in one change" );
			var course = new Course( world );
			var bodies = Enumerable.Range( 0, 4 ).Select( world.SpawnFor ).Select( p => new BBox( p + new Vector3( -16, -16, 0 ), p + new Vector3( 16, 16, 72 ) ) ).ToArray();
			var add = Change.Decode( new Change { Added = parts }.Encode() );
			c.That( add != null && add.Added.SequenceEqual( parts ), $"{name}: starter parts survive the wire" );
			string refused = course.Check( new Change { Added = parts }, bodies );
			c.That( refused == null, $"{name}: starter parts are allowed: {refused}{(refused != null ? Blame( world, parts ) : "")}" );
			course.Apply( course.Number( new Change { Added = parts }, 0 ) );
			foreach ( var p in parts.Where( p => p.Mount == 0 && (p.Info.Pad || p.Info.Prop) ) )
				c.That( ground.Solid( p.Position ) && MathF.Abs( ground.HeightAt( p.Position ) - p.Position.z ) < 6, $"{name}: {p.Kind} rests on the ground at {p.Position}" );

			var scenery = world.Scenery;
			c.That( scenery.SequenceEqual( world.Plant( world.CreateGround() ) ), $"{name}: scenery repeats" );
			c.That( scenery.Count is > 150 and < 750, $"{name}: {scenery.Count} scenery items" );
			c.That( scenery.All( s => s.Removable == (Planter.Tree( s.Model ) || Planter.Rock( s.Model )) && s.Position.IsFinite ), $"{name}: only trees and rocks can be cleared" );
			foreach ( var s in scenery.Where( s => !Planter.Floats( s.Model ) ) )
			{
				float r = Planter.Radius( s.Model ) * s.Scale * .8f;
				foreach ( var p in parts )
				{
					var b = Solids.Bounds( p );
					c.That( s.Position.x + r < b.Mins.x || s.Position.x - r > b.Maxs.x || s.Position.y + r < b.Mins.y || s.Position.y - r > b.Maxs.y, $"{name}: {s.Model} at {s.Position} touches {p.Kind}" );
				}
				c.That( ground.HeightAt( s.Position ) >= s.Position.z - .5f, $"{name}: {s.Model} floats at {s.Position}" );
				foreach ( var route in look.Routes( ground ) )
					for ( int i = 1; i < route.Points.Length; i++ )
						c.That( Planter.Beside( route.Points[i - 1], route.Points[i], s.Position.x, s.Position.y ) > r + 60, $"{name}: {s.Model} at {s.Position} stands in {route.Name}" );
			}
			for ( int i = 0; i < 4; i++ )
			{
				var p = world.SpawnFor( i );
				float z = ground.Sample( p.x, p.y, out var n );
				c.That( ground.Solid( p ) && n.z > .995f && p.z - z is > -.6f and < 5, $"{name}: spawn {i} is safe, {p.z - z:0.0} above, {n.z}" );
				c.That( scenery.All( s => Shape.Length( s.Position.x - p.x, s.Position.y - p.y ) > Planter.Radius( s.Model ) * s.Scale + 60 ), $"{name}: spawn {i} is clear" );
			}

			int square = Flat( course );
			c.Note( $"{name}: {parts.Length} parts, {scenery.Count} scenery, largest empty level square {square * 100} in" );
			c.That( square >= (name == "yard" ? 50 : 15), $"{name}: building room {square}" );
			if ( name is "breakwater" or "spillway" ) Grades( c, look, ground );
			Chunks( c, look, course );
			Rides( c, look, course );
			if ( Environment.GetEnvironmentVariable( "WORLD_EXPORT" ) is { Length: > 0 } folder ) Export( folder, look, course );
		}
	}

	static string Blame( WorldPreset world, Piece[] parts )
	{
		var course = new Course( world );
		for ( int i = 0; i < parts.Length; i++ )
		{
			var why = course.Check( new Change { Added = parts.Take( i + 1 ).ToArray() } );
			if ( why != null ) return $" from {parts[i]}";
		}
		return " because of a body";
	}

	/// <summary>Side of the largest level square with no part or scenery in it, in cells.</summary>
	static int Flat( Course course )
	{
		var g = course.Ground;
		int n = g.Cells, best = 0;
		var blocked = new bool[n, n];
		foreach ( var s in course.Preset.Scenery )
		{
			int x = (int)((s.Position.x + g.Extent) / 100), y = (int)((s.Position.y + g.Extent) / 100);
			if ( x >= 0 && y >= 0 && x < n && y < n ) blocked[x, y] = true;
		}
		foreach ( var p in course.Pieces.Values )
		{
			var b = Solids.Bounds( p );
			for ( int x = (int)((b.Mins.x + g.Extent) / 100); x <= (int)((b.Maxs.x + g.Extent) / 100); x++ )
				for ( int y = (int)((b.Mins.y + g.Extent) / 100); y <= (int)((b.Maxs.y + g.Extent) / 100); y++ ) blocked[x, y] = true;
		}
		var size = new int[n + 1, n + 1];
		for ( int y = 0; y < n; y++ )
			for ( int x = 0; x < n; x++ )
			{
				g.Sample( g.X( x ) + 60, g.X( y ) + 40, out var a );
				g.Sample( g.X( x ) + 40, g.X( y ) + 60, out var b );
				bool level = a.z > .9995f && b.z > .9995f && g.Solid( x, y ) && !blocked[x, y] && (course.Preset.Water is not float sea || g.Height( x, y ) > sea + 20);
				size[x + 1, y + 1] = level ? 1 + Math.Min( size[x, y], Math.Min( size[x + 1, y], size[x, y + 1] ) ) : 0;
				best = Math.Max( best, size[x + 1, y + 1] );
			}
		return best;
	}

	static void Grades( Check c, WorldLook look, Ground ground )
	{
		foreach ( var route in look.Routes( ground ).Where( r => r.Name is "Loop" or "Cliff jump" or "Way back" or "Low route" or "High route" ) )
		{
			float worst = 0;
			var where = Vector3.Zero;
			for ( int i = 1; i < route.Points.Length - (route.Name == "Cliff jump" ? 3 : route.Name == "High route" ? 5 : 1); i++ )
			{
				Vector3 a = route.Points[i - 1], b = route.Points[i];
				var side = Vector3.Cross( Vector3.Up, (b - a).WithZ( 0 ).Normal );
				foreach ( float t in new[] { 0f, .33f, .67f } )
					foreach ( int s in new[] { -160, -80, 0, 80, 160 } )
					{
						var p = Vector3.Lerp( a, b, t ) + side * s;
						ground.Sample( p.x, p.y, out var n );
						float slope = MathF.Acos( n.z ) * 180 / MathF.PI;
						if ( slope > worst ) { worst = slope; where = p; }
					}
			}
			c.Note( $"{look.Preset.Key}: {route.Name} steepest {worst:0.0} degrees" );
			c.That( worst < 20, $"{look.Preset.Key}: {route.Name} is {worst:0.0} degrees at {where}" );
		}
	}

	static void Chunks( Check c, WorldLook look, Course course )
	{
		var mesh = new GroundMesh( look, course.Ground );
		var clock = System.Diagnostics.Stopwatch.StartNew();
		int faces = 0, count = mesh.Across * mesh.Across;
		int bright = 0;
		var sky = look.Sky;
		static float Linear( byte v ) => MathF.Pow( v / 255f, 2.2f );
		for ( int i = 0; i < count; i++ ) mesh.Build( i );
		clock.Restart();
		for ( int i = 0; i < count; i++ )
		{
			var f = mesh.Build( i );
			faces += f.Vertices.Count / 3;
			foreach ( var p in f.Vertices )
			{
				// What the engine shows: paint times sun, sky and ambient. Above one it turns white.
				float sun = MathF.Max( 0, -Vector3.Dot( p.Normal, sky.Sun.Forward ) );
				if ( Linear( p.Color.r ) * (sky.Light.r * sun + sky.Fill.r + sky.Ambient.r) > 1 || Linear( p.Color.g ) * (sky.Light.g * sun + sky.Fill.g + sky.Ambient.g) > 1 ) bright++;
			}
			foreach ( var p in f.Vertices ) if ( !p.Position.IsFinite ) { c.That( false, "finite mesh" ); break; }
		}
		c.Note( $"{look.Preset.Key}: {faces} ground triangles, {clock.Elapsed.TotalMilliseconds / count:0.0} ms a chunk" );
		c.That( bright == 0, $"{look.Preset.Key}: {bright} ground vertices clip to white" );
		int corner = course.Ground.Index( 16, 32 );
		c.That( mesh.ChunksOf( corner ).Count() == 4 && mesh.ChunksOf( course.Ground.Index( 17, 33 ) ).Count() == 1 && mesh.ChunksOf( 0 ).Count() == 1, "a corner vertex rebuilds four chunks" );
	}

	/// <summary>A runner with the game's own velocity rules, moved against the real hulls and ground.</summary>
	sealed class Runner
	{
		public Vector3 Feet, V;
		public bool Grounded = true;
		public readonly List<PieceKind> Hits = new();
		public readonly List<(Vector3 From, Vector3 To)> Flights = new();
		public string Stuck;
		public Vector3 Bank;
		public float Peak;
		readonly HullRoad road;
		readonly Course course;
		readonly PadLatch latch = new();
		RideState state = RideState.Fresh;
		Vector3 off;
		static readonly Vector3 Half = new( 8, 8, 36 ), Upper = new( 8, 8, 27 );

		public Runner( Course course, Vector3 feet, Vector3 v ) => (this.course, road, Feet, V) = (course, new HullRoad( course ), feet, v);

		bool Floor( Vector3 at, float up, float down, out RoadHit best )
		{
			best = default;
			bool any = false;
			foreach ( var (x, y) in new[] { (0, 0), (8, 8), (8, -8), (-8, 8), (-8, -8) } )
				if ( road.Probe( at + new Vector3( x, y, up ), up + down, out var hit ) && hit.Normal.z > .7f && (!any || hit.Height > best.Height) ) { best = hit; any = true; }
			return any;
		}

		public void Step( Vector3 wish )
		{
			var from = Feet;
			var under = Vector3.Up;
			if ( Grounded )
			{
				var next = Feet + V.WithZ( 0 ) * Dt;
				if ( road.Sweep( Feet + Vector3.Up * 46, next + Vector3.Up * 46, Rotation.Identity, Upper, out var wall ) && !wall.Inside && wall.Normal.z < .7f )
				{
					Stuck ??= $"ran into something at {Feet}";
					V = Ride.Clip( V, wall.Normal );
					next = Feet;
				}
				if ( Floor( next, 18, 18, out var hit ) ) { Feet = next.WithZ( hit.Height ); under = hit.Normal; }
				else { Feet = next; Grounded = false; off = from; }
			}
			else
			{
				V += Vector3.Down * (Ride.Gravity * Dt);
				float left = Dt;
				for ( int i = 0; i < 4 && left > 1e-4f; i++ )
				{
					var next = Feet + V * left;
					if ( !road.Sweep( Feet + Vector3.Up * 36.2f, next + Vector3.Up * 36.2f, Rotation.Identity, Half, out var hit ) ) { Feet = next; break; }
					Feet += V * (left * MathF.Max( 0, hit.Fraction - .01f )) + hit.Normal * .05f;
					left *= 1 - hit.Fraction;
					if ( hit.Normal.z > .7f )
					{
						V = Ride.Land( V, hit.Normal );
						Grounded = true;
						state.Normal = under = hit.Normal;
						state.Grace = .1f;
						Flights.Add( (off, Feet) );
						break;
					}
					if ( hit.Normal.z > .1f ) Bank = hit.Normal.WithZ( 0 ).Normal;
					V = Ride.Clip( V, hit.Normal );
				}
			}
			if ( Grounded ) Bank = Vector3.Zero;
			float friction = 0;
			if ( Grounded ) V = Ride.Ground( ref state, V, under, wish, false, Dt, out friction );
			var real = Grounded ? Ride.Surface( V, under ) : V;
			bool launched = false;
			if ( latch.Step( course, from + Vector3.Up * 36, Feet + Vector3.Up * 36, Rotation.Identity, Half, Dt, ref real, out var kind ) )
			{
				state.Grace = Ride.GraceLong;
				launched = Pads.Launches( kind );
				V = launched || !Grounded ? real : real.WithZ( 0 );
				Hits.Add( kind );
			}
			if ( Grounded && !launched )
			{
				var climb = Ride.Lip( state );
				var launch = Ride.Launch( V, under, climb );
				var way = V.WithZ( 0 ).Normal;
				float Rel( float d ) => Floor( Feet + way * d, 60, 400, out var h ) ? h.Height - Feet.z : -400;
				if ( climb.z < .999f && Ride.Leaves( launch, Rel( 8 + launch.WithZ( 0 ).Length * Dt ), Rel( 48 + launch.WithZ( 0 ).Length * Dt ), Dt ) ) { V = launch; launched = true; }
			}
			if ( launched && Grounded ) { Grounded = false; off = Feet; }
			if ( Grounded )
			{
				float before = V.Length;
				V = Ride.Hold( Ride.Native( V, wish, true, friction, Dt ), before );
			}
			else V = Ride.Native( V, wish, false, 0, Dt );
			Peak = MathF.Max( Peak, V.WithZ( 0 ).Length );
		}
	}

	static void Rides( Check c, WorldLook look, Course course )
	{
		var world = look.Preset;
		var plain = new Course( world );
		foreach ( var route in look.Routes( course.Ground ) )
		{
			foreach ( var (label, speed, strips) in new[] { ("slow", 200f, false), ("run", 320f, true), ("fast", 700f, true) } )
			{
				var track = course;
				if ( !strips )
				{
					track = new Course( world );
					track.Apply( new Change { Added = course.Pieces.Values.Where( p => p.Kind != PieceKind.BoostStrip ).ToArray() } );
				}
				var first = route.Points[0];
				int next = 1;
				var way = (route.Points[1] - first).WithZ( 0 ).Normal;
				var run = new Runner( track, first.WithZ( MathF.Max( first.z, course.Ground.HeightAt( first ) ) ), way * speed );
				float time = 0;
				bool lost = false;
				for ( ; time < 90; time += Dt )
				{
					while ( next < route.Points.Length - 1 && (Vector3.Dot( (route.Points[next] - run.Feet).WithZ( 0 ), (route.Points[next] - route.Points[next - 1]).WithZ( 0 ) ) < 0 || (route.Points[next] - run.Feet).WithZ( 0 ).Length < 60) ) next++;
					var to = (route.Points[next] - run.Feet).WithZ( 0 );
					bool end = next == route.Points.Length - 1 && Vector3.Dot( to, (route.Points[next] - route.Points[next - 1]).WithZ( 0 ) ) < 0;
					if ( end && run.Grounded ) break;
					// On a bank, hold the key into the face like a surfer does.
					run.Step( route.Surf && !run.Grounded ? run.Bank * (run.V.z < -30 ? -320 : 0) : to.Length < 1 ? way * 320 : to.Normal * 320 );
					if ( run.Feet.z < world.KillZ || !run.Feet.IsFinite || MathF.Abs( run.Feet.x ) > 8000 || MathF.Abs( run.Feet.y ) > 8000 ) { lost = true; break; }
				}
				string flights = string.Join( " ", run.Flights.Where( f => (f.To - f.From).Length > 300 ).Select( f => $"{(f.To - f.From).WithZ( 0 ).Length:0}" ) );
				c.Note( $"{world.Key}: {route.Name} {label}: {time:0.0} s, peak {run.Peak:0}, flights {flights}, ends {run.Feet.x:0} {run.Feet.y:0} {run.Feet.z:0}{(run.Stuck != null ? ", " + run.Stuck : "")}" );
				c.That( !lost, $"{world.Key}: {route.Name} {label} falls out at {run.Feet}" );
				c.That( time < 89, $"{world.Key}: {route.Name} {label} never arrives, stopped at {run.Feet}: {run.Stuck}" );
				if ( !route.Surf ) c.That( run.Stuck == null, $"{world.Key}: {route.Name} {label} {run.Stuck}" );
			}

			// The buggy, flat out on the same line, first without strips and then with everything.
			if ( world.Key == "cloudworks" && route.Name == "Tower" || route.Surf ) continue;
			var trail = new Trail( false, 0, route.Points );
			var hits = new List<PieceKind>();
			foreach ( bool strips in new[] { false, true } )
			{
				var track = course;
				if ( !strips )
				{
					track = new Course( world );
					track.Apply( new Change { Added = course.Pieces.Values.Where( p => p.Kind != PieceKind.BoostStrip ).ToArray() } );
				}
				var (start, yaw) = trail.At( 0 );
				var car = new BuggyMotion { Road = new HullRoad( track ), Course = track, Fired = hits.Add };
				car.Place( start.WithZ( MathF.Max( start.z, course.Ground.HeightAt( start ) ) + 2 ), yaw, Rotation.FromYaw( yaw ).Forward * 300 );
				float time = 0, top = 0, wide = 0;
				hits.Clear();
				var worst = Vector3.Zero;
				bool gone = false;
				for ( ; time < 90; time += Dt )
				{
					var (off, _, along) = trail.Nearest( car.Position.x, car.Position.y );
					if ( along > trail.Length - 150 && !car.Airborne ) break;
					if ( off > wide ) { wide = off; worst = car.Position; }
					// Look about half a second ahead, like a driver does.
					var to = trail.At( along + 140 + car.Velocity.Length * .45f ).Point - car.Position;
					float turn = MathF.IEEERemainder( MathF.Atan2( to.y, to.x ) * 180 / MathF.PI - car.Yaw, 360 );
					car.Tick( 1, Math.Clamp( turn / 12, -1, 1 ), false, Dt );
					top = MathF.Max( top, car.Velocity.WithZ( 0 ).Length );
					if ( car.Position.z < world.KillZ ) { gone = true; break; }
				}
				string how = strips ? "buggy" : "buggy without strips";
				c.Note( $"{world.Key}: {route.Name} {how}: {time:0.0} s, peak {top:0}, {wide:0} off the line at {worst.x:0} {worst.y:0}, {hits.Count( Pads.Launches )} launches, ends {car.Position.x:0} {car.Position.y:0} {car.Position.z:0}" );
				c.That( !gone && time < 89, $"{world.Key}: {route.Name} {how} {(gone ? "falls out" : "never arrives")} at {car.Position}" );
				// With strips the car runs wide on to the shoulder, because this driver never lifts.
				c.That( wide < (strips ? 600 : 330), $"{world.Key}: {route.Name} {how} leaves the road by {wide:0} at {worst}" );
				c.That( !track.Pieces.Values.Any( p => Pads.Launches( p.Kind ) && trail.Nearest( p.Position.x, p.Position.y ).Distance < 20 && trail.Nearest( p.Position.x, p.Position.y ).Along > 30 ) || hits.Any( Pads.Launches ), $"{world.Key}: {route.Name} {how} misses every launch" );
			}
		}
	}

	static void Export( string folder, WorldLook look, Course course )
	{
		Directory.CreateDirectory( folder );
		using var w = new BinaryWriter( File.Create( Path.Combine( folder, look.Preset.Key + ".bin" ) ) );
		var world = look.Preset;
		void Layer( string name, IEnumerable<Facets> meshes )
		{
			var all = meshes.SelectMany( m => m.Vertices ).ToArray();
			w.Write( name.PadRight( 16 )[..16].ToCharArray() );
			w.Write( all.Length );
			foreach ( var v in all ) { w.Write( v.Position.x ); w.Write( v.Position.y ); w.Write( v.Position.z ); }
			foreach ( var v in all ) { w.Write( v.Color.r ); w.Write( v.Color.g ); w.Write( v.Color.b ); w.Write( v.Color.a ); }
		}
		void Say( string s ) { var b = System.Text.Encoding.UTF8.GetBytes( s ); w.Write( b.Length ); w.Write( b ); }
		float F( Color v, int i ) => i == 0 ? v.r : i == 1 ? v.g : v.b;
		var sky = look.Sky;
		string Shot( Shot s ) => FormattableString.Invariant( $"[{s.Target.x},{s.Target.y},{s.Target.z},{s.Distance},{s.Height},{s.Yaw},{s.Fov}]" );
		var sun = sky.Sun.Forward;
		Say( FormattableString.Invariant( $"{{\"menu\":{Shot( look.Menu )},\"overview\":{Shot( look.Overview )},\"sun\":[{sun.x},{sun.y},{sun.z}],\"light\":[{F( sky.Light, 0 )},{F( sky.Light, 1 )},{F( sky.Light, 2 )}],\"ambient\":[{F( sky.Ambient + sky.Fill, 0 )},{F( sky.Ambient + sky.Fill, 1 )},{F( sky.Ambient + sky.Fill, 2 )}],\"haze\":[{F( sky.Haze, 0 )},{F( sky.Haze, 1 )},{F( sky.Haze, 2 )}],\"scenery\":[{string.Join( ",", world.Scenery.Select( s => FormattableString.Invariant( $"[\"{s.Model}\",{s.Position.x},{s.Position.y},{s.Position.z},{s.Yaw},{s.Scale}]" ) ) )}]}}" ) );
		var mesh = new GroundMesh( look, course.Ground );
		Layer( "ground", Enumerable.Range( 0, mesh.Across * mesh.Across ).Select( mesh.Build ) );
		Layer( "parts", course.Pieces.Values.Select( p =>
		{
			var skin = PieceShapes.Make( p.Kind );
			var placed = new Facets();
			foreach ( var v in skin.Vertices ) placed.Vertices.Add( v with { Position = p.Position + p.Rotation * v.Position } );
			return placed;
		} ) );
		Layer( "sky", new[] { Horizon.Dome( sky ), Horizon.Sun( sky ), Horizon.Banks( 331 ) } );
		Layer( "peaks", new[] { Horizon.Peaks( look, 97 ) } );
		Layer( "sea", world.Water is float level ? new[] { Horizon.Sea( course.Ground, level ), Horizon.Surf( course.Ground, level ) } : new[] { Horizon.CloudSea( world.KillZ - 20 ) } );
	}
}
