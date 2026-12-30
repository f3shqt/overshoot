using Overshoot;
public static class BuildChecks
{
	static Course World( Func<float, float, float> height = null ) => new( new WorldPreset { Key = "test", Cells = 60, Water = null, Height = height ?? (( x, y ) => 0) } );
	static void Commit( Course course, Change change ) => course.Apply( course.Number( change, 0 ) );
	static Aim Down( Course course, float x, float y, PieceKind kind ) => Aiming.Cast( course, new Vector3( x, y, 900 ), Vector3.Down, 2000, Placing.Targets( kind ) );
	static Aim Ray( Course course, Vector3 from, Vector3 to, PieceKind kind ) => Aiming.Cast( course, from, to - from, 3000, Placing.Targets( kind ) );
	static bool OnGrid( float v ) => MathF.Abs( v / 50 - MathF.Round( v / 50 ) ) < .001f;
	static bool Close( Vector3 a, Vector3 b, float d = .02f ) => (a - b).Length < d;

	static int Put( Check c, Course course, Aim aim, Hand hand, string what )
	{
		var spot = Placing.At( course, aim, hand );
		var problem = spot.Problem ?? course.Check( spot.Change );
		c.That( aim.Hit && problem == null, $"{what}: {problem} at {spot.Piece.Position}" );
		int id = course.NextId;
		Commit( course, spot.Change );
		return id;
	}

	public static void Run( Check c )
	{
		Rays( c );
		Grid( c );
		Ramps( c );
		Banks( c );
		Turns( c );
		Plates( c );
		Drags( c );
		Groups( c );
		Brushes( c );
		Above( c );
	}

	/// <summary>The same tools from a camera high over the course.</summary>
	static void Above( Check c )
	{
		var course = World( ( x, y ) => x < -1000 ? 200 : 0 );
		Commit( course, Placing.Make( new[] { new Piece( -1, PieceKind.Deck, new( 0, 0, 0 ), Rotation.Identity ) } ) );
		var eye = new Vector3( -4000, -3000, 9000 );
		Aim To( Vector3 at, PieceKind kind ) => Aiming.Cast( course, eye, at - eye, 60000, Placing.Targets( kind ) );
		var ground = To( new( 810, 420, 0 ), PieceKind.Block );
		c.That( ground.Hit && ground.Piece == 0 && Close( ground.Point, new( 810, 420, 0 ), .5f ), $"ground from above {ground.Point}" );
		var hill = To( new( -1500, 420, 200 ), PieceKind.Block );
		c.That( Close( hill.Point, new( -1500, 420, 200 ), .5f ), $"high ground from above {hill.Point}" );
		var top = Placing.At( course, To( new( 30, 30, 25 ), PieceKind.Block ), new( PieceKind.Block ) );
		c.That( Close( top.Piece.Position, new( 25, 25, 25 ), .1f ) && course.Check( top.Change ) == null, $"on a deck from above {top.Piece.Position}" );
		var plane = Aiming.OnPlane( course, eye, new Vector3( 610, 410, 300 ) - eye, 60000, 300, Placing.Targets( PieceKind.Deck ) );
		var air = Placing.At( course, plane, new( PieceKind.Deck ) );
		c.That( plane.Air && Close( air.Piece.Position, new( 600, 400, 300 ) ) && course.Check( air.Change ) == null, $"on the working plane {air.Piece.Position}" );
		var blocked = Aiming.OnPlane( course, eye, new Vector3( 30, 30, 25 ) - eye, 60000, 0, Placing.Targets( PieceKind.Block ) );
		c.That( blocked.Piece == 1 && !blocked.Air, "a part in front of the plane wins" );
		var set = course.Pieces.Values.Concat( new[] { new Piece( 900, PieceKind.Block, new( 125, 25, 0 ), Rotation.Identity ) } ).ToArray();
		var raised = Editing.Place( course, set, plane, new( PieceKind.Block ), true, out _ );
		c.That( raised.All( p => p.Position.z == 300 ), "a set goes on the plane too" );
		c.That( Aiming.Cast( course, eye, new Vector3( 1, 1, .2f ), 60000 ).Hit == false, "looking away finds nothing" );
	}

	static void Rays( Check c )
	{
		var course = World( ( x, y ) => x > 500 ? 100 : 0 );
		var a = Aiming.Cast( course, new Vector3( 0, 0, 64 ), new Vector3( 1, 0, -1 ), 1000 );
		c.That( a.Hit && a.Piece == 0 && Close( a.Point, new( 64, 0, 0 ), .1f ) && a.Normal.z > .999f, $"ground ray {a.Point}" );
		c.That( !Aiming.Cast( course, new Vector3( 0, 0, 64 ), Vector3.Up, 1000 ).Hit, "sky" );
		Put( c, course, Down( course, 25, 25, PieceKind.Block ), new( PieceKind.Block ), "block" );
		var side = Aiming.Cast( course, new Vector3( -300, 25, 25 ), Vector3.Forward, 1000 );
		c.That( side.Piece == 1 && side.Normal.x < -.999f && MathF.Abs( side.Distance - 300 ) < .01f, "block side" );
		foreach ( var info in PieceInfo.All )
			foreach ( var hull in Aiming.Shape( info.Kind ) )
				c.That( hull.Length >= 4 && hull.All( f => f.Points.Length >= 3 ), $"closed hull {info.Name}" );
	}

	static void Grid( Check c )
	{
		foreach ( var info in PieceInfo.All )
			for ( int q = 0; q < 4; q++ )
			{
				var course = World();
				var aim = Down( course, 137, -261, info.Kind );
				var spot = Placing.At( course, aim, new( info.Kind, q ) );
				c.That( spot.Problem == null && course.Check( spot.Change ) == null, $"{info.Name} on open ground: {spot.Problem ?? course.Check( spot.Change )}" );
				if ( !info.Structure ) continue;
				var b = Solids.Bounds( spot.Piece );
				c.That( OnGrid( b.Mins.x ) && OnGrid( b.Mins.y ) && OnGrid( b.Maxs.x ) && OnGrid( b.Maxs.y ) && b.Mins.z == 0, $"{info.Name} turn {q} sits on the grid: {b.Mins} {b.Maxs}" );
				// Stack and set beside, from every side.
				Commit( course, spot.Change );
				if ( info.Rise > 0 || info.Kind == PieceKind.BankedTurn ) continue;
				var top = Placing.At( course, Down( course, spot.Piece.Position.x + 1, spot.Piece.Position.y + 1, info.Kind ), new( info.Kind, q ) );
				c.That( top.Piece.Position.z == info.Size.z && course.Check( top.Change ) == null, $"{info.Name} stacks" );
				foreach ( var way in new[] { Vector3.Forward, Vector3.Left, Vector3.Backward, Vector3.Right } )
				{
					var middle = spot.Piece.Position + Vector3.Up * 6;
					var next = Placing.At( course, Ray( course, middle + way * 400, middle, info.Kind ), new( info.Kind, q ) );
					float reach = MathF.Abs( way.x ) > .5f ? b.Maxs.x - b.Mins.x : b.Maxs.y - b.Mins.y;
					c.That( Close( next.Piece.Position, spot.Piece.Position + way * reach ) && course.Check( next.Change ) == null, $"{info.Name} beside {way}: {next.Piece.Position - spot.Piece.Position}" );
				}
			}

		// Under a floating deck, and on rough ground.
		var air = World();
		Commit( air, Placing.Make( new[] { new Piece( -1, PieceKind.Deck, new( 0, 0, 300 ), Rotation.Identity ) } ) );
		var under = Placing.At( air, Ray( air, new( 10, 10, 40 ), new( 10, 10, 200 ), PieceKind.Block ), new( PieceKind.Block ) );
		c.That( under.Piece.Position.z == 250 && air.Check( under.Change ) == null, $"hangs under a deck {under.Piece.Position}" );
		var hill = World( ( x, y ) => 30 + x * .1f );
		var ramp = Placing.At( hill, Down( hill, 25, 0, PieceKind.LongRamp ), new( PieceKind.LongRamp ) ).Piece;
		float foot = hill.Ground.HeightAt( ramp.Position + ramp.Rotation * new Vector3( -75, 0, 0 ) );
		c.That( ramp.Position.z % 25 == 0 && ramp.Position.z >= foot - 2.1f && ramp.Position.z < foot + 25, $"rough ground keeps the edge clear: {ramp.Position.z} over {foot}" );
	}

	static Vector3 High( Piece p ) => p.Position + p.Rotation * new Vector3( p.Info.Size.x / 2, 0, p.Info.Rise );
	static Vector3 Low( Piece p ) => p.Position + p.Rotation * new Vector3( -p.Info.Size.x / 2, 0, 0 );

	static void Ramps( Check c )
	{
		for ( int q = 0; q < 4; q++ )
			foreach ( var (a, b) in new[] { (PieceKind.LongRamp, PieceKind.LongRamp), (PieceKind.Wedge, PieceKind.Wedge), (PieceKind.Wedge, PieceKind.LongRamp), (PieceKind.LongRamp, PieceKind.Wedge) } )
			{
				var course = World();
				var one = course.Find( Put( c, course, Down( course, 30, 30, a ), new( a, q ), "first ramp" ) ).Value;
				var upper = one.Position + one.Rotation * new Vector3( one.Info.Size.x * .3f, 0, 0 );
				// The hand still faces some other way. The ramp decides.
				var two = course.Find( Put( c, course, Down( course, upper.x, upper.y, b ), new( b, q + 1 ), $"{a} then {b}" ) ).Value;
				var gap = Low( two ) - High( one );
				float lateral = MathF.Abs( Vector3.Dot( gap, one.Rotation.Left ) );
				c.That( MathF.Abs( gap.z ) < .01f && MathF.Abs( Vector3.Dot( gap, one.Rotation.Forward ) ) < .01f && lateral < 25.1f && two.Rotation == one.Rotation, $"{a} to {b} joins exactly: {gap}" );
				var peak = Placing.At( course, Down( course, upper.x, upper.y, b ), new( b, q, 2 ) );
				c.That( MathF.Abs( High( peak.Piece ).z - High( one ).z ) < .01f && Vector3.Dot( peak.Piece.Rotation.Forward, one.Rotation.Forward ) < -.99f, "two turns come back down" );
				if ( a != b ) continue;
				var third = Placing.At( course, Down( course, upper.x, upper.y, b ), new( b ) );
				c.That( Close( Low( third.Piece ), High( two ) ), "aiming at the first ramp extends the end of the run" );
				var spot = High( two ) - two.Rotation.Forward * 5;
				var deck = Placing.At( course, Down( course, spot.x, spot.y, PieceKind.Deck ), new( PieceKind.Deck ) );
				c.That( MathF.Abs( deck.Piece.Position.z + 25 - High( two ).z ) < .01f && course.Check( deck.Change ) == null, $"deck meets the top flush: {deck.Piece.Position.z} {course.Check( deck.Change )}" );
				var box = Placing.At( course, Down( course, spot.x, spot.y, PieceKind.Block ), new( PieceKind.Block ) );
				c.That( MathF.Abs( box.Piece.Position.z + 50 - High( two ).z ) < .01f && course.Check( box.Change ) == null, "block meets the top flush" );
				Commit( course, deck.Change );
				var on = deck.Piece.Position + one.Rotation.Forward * 104 + Vector3.Up * 20;
				var climb = Placing.At( course, Ray( course, on + one.Rotation.Forward * 200, on, b ), new( b, q ) );
				c.That( MathF.Abs( Low( climb.Piece ).z - High( two ).z ) < .01f && course.Check( climb.Change ) == null, $"ramp climbs on from the deck {climb.Piece.Position} {course.Check( climb.Change )}" );
			}
		// Up in the air the lower half leads down.
		var sky = World();
		Commit( sky, Placing.Make( new[] { new Piece( -1, PieceKind.LongRamp, new( 25, 0, 300 ), Rotation.Identity ) } ) );
		var down = Placing.At( sky, Down( sky, -20, 0, PieceKind.LongRamp ), new( PieceKind.LongRamp ) );
		c.That( Close( High( down.Piece ), new( -50, 0, 300 ) ), "lower half continues down" );
		var beside = Placing.At( sky, Ray( sky, new( 25, 400, 305 ), new( 25, 0, 305 ), PieceKind.LongRamp ), new( PieceKind.LongRamp, 2 ) );
		c.That( Close( beside.Piece.Position, new( 25, 100, 300 ) ), "side by side" );
		// A wedge leads up to the edge of a deck.
		var yard = World();
		Commit( yard, Placing.Make( new[] { new Piece( -1, PieceKind.Deck, new( 0, 0, 0 ), Rotation.Identity ) } ) );
		var lead = Placing.At( yard, Ray( yard, new( -400, 20, 20 ), new( 0, 20, 20 ), PieceKind.Wedge ), new( PieceKind.Wedge ) );
		c.That( MathF.Abs( High( lead.Piece ).z - 25 ) < .01f && lead.Piece.Position.x == -125 && yard.Check( lead.Change ) == null, $"wedge leads onto a deck {lead.Piece.Position}" );
	}

	static void Banks( Check c )
	{
		foreach ( var kind in new[] { PieceKind.SurfBank, PieceKind.SmallBank } )
			for ( int q = 0; q < 4; q++ )
			{
				var course = World();
				var one = course.Find( Put( c, course, Down( course, 0, 0, kind ), new( kind, q ), "bank" ) ).Value;
				var spot = one.Position + one.Rotation * new Vector3( 10, 30, 0 );
				var two = course.Find( Put( c, course, Down( course, spot.x, spot.y, kind ), new( kind, q + 1 ), "bank extension" ) ).Value;
				c.That( Close( two.Position, one.Position + one.Rotation.Left * one.Info.Size.y ) && two.Rotation == one.Rotation, "bank extends along its length" );
				var three = Placing.At( course, Down( course, spot.x, spot.y, kind ), new( kind ) );
				c.That( Close( three.Piece.Position, one.Position + one.Rotation.Left * one.Info.Size.y * 2 ), "and keeps going past the end" );
				var other = one.Position + one.Rotation * new Vector3( 10, -30, 0 );
				c.That( Close( Placing.At( course, Down( course, other.x, other.y, kind ), new( kind ) ).Piece.Position, one.Position - one.Rotation.Left * one.Info.Size.y ), "the other half goes the other way" );
				var ridge = Placing.At( course, Down( course, spot.x, spot.y, kind ), new( kind, 0, 2 ) );
				c.That( Close( High( ridge.Piece ), High( one ) ) && course.Check( ridge.Change ) == null, "two turns make a ridge" );
				var ledge = Placing.At( course, Down( course, spot.x, spot.y, PieceKind.Deck ), new( PieceKind.Deck ) );
				c.That( MathF.Abs( ledge.Piece.Position.z + 25 - High( one ).z ) < .01f && course.Check( ledge.Change ) == null, "deck along the top" );
			}
	}

	static void Turns( Check c )
	{
		for ( int q = 0; q < 4; q++ )
		{
			var course = World();
			var deck = course.Find( Put( c, course, Down( course, 0, 0, PieceKind.Deck ), new( PieceKind.Deck, q ), "deck" ) ).Value;
			var way = Placing.Quarter( q ).Forward;
			var face = deck.Position + way * 100 + Vector3.Up * 12;
			var turn = Placing.At( course, Ray( course, face + way * 300, face, PieceKind.BankedTurn ), new( PieceKind.BankedTurn ) ).Piece;
			var entry = turn.Position + turn.Rotation * new Vector3( -200, -50, 0 );
			c.That( Close( entry, deck.Position + way * 100 + Vector3.Up * 25 ) && course.Check( Placing.Make( new[] { turn } ) ) == null, $"turn meets a deck {entry}" );
			var right = Placing.At( course, Ray( course, face + way * 300, face, PieceKind.BankedTurn ), new( PieceKind.BankedTurn, 0, 1 ) ).Piece;
			c.That( Close( right.Position + right.Rotation * new Vector3( 50, 200, 0 ), deck.Position + way * 100 + Vector3.Up * 25 ), "one press makes it a right turn" );
			Commit( course, Placing.Make( new[] { turn } ) );
			var spot = turn.Position + turn.Rotation * new Vector3( 100, 100, 0 );
			var next = Placing.At( course, Down( course, spot.x, spot.y, PieceKind.BankedTurn ), new( PieceKind.BankedTurn ) );
			c.That( Close( next.Piece.Position, turn.Position + turn.Rotation.Left * 400, .1f ) && course.Check( next.Change ) == null, $"turn to turn {next.Piece.Position} {course.Check( next.Change )}" );
			var ramp = Placing.At( course, Down( course, spot.x, spot.y, PieceKind.LongRamp ), new( PieceKind.LongRamp ) );
			c.That( Vector3.Dot( ramp.Piece.Rotation.Forward, turn.Rotation.Left ) > .99f && Low( ramp.Piece ).z == 25 && course.Check( ramp.Change ) == null, "ramp out of a turn" );
		}
	}

	static void Plates( Check c )
	{
		var course = World();
		int wedge = Put( c, course, Down( course, 25, 25, PieceKind.Wedge ), new( PieceKind.Wedge ), "wedge" );
		foreach ( var kind in new[] { PieceKind.BoostStrip, PieceKind.JumpPad, PieceKind.LaunchPad, PieceKind.Rebound } )
		{
			var pad = Placing.At( course, Down( course, 25, 25, kind ), new( kind ) ).Piece;
			float angle = MathF.Atan2( pad.Rotation.Forward.z, pad.Rotation.Forward.x ) * 180 / MathF.PI;
			c.Near( angle, 26.565f, .01f, $"{kind} takes the true slope" );
			c.That( pad.Mount == wedge && course.Check( Placing.Make( new[] { pad } ) ) == null, "mounted to the wedge" );
			var back = Placing.At( course, Down( course, 25, 25, kind ), new( kind, 2 ) ).Piece;
			c.That( back.Rotation.Forward.x < -.8f && back.Rotation.Forward.z < -.4f, "facing downhill points it downhill" );
			var turned = Placing.At( course, Down( course, 25, 25, kind ), new( kind, 0, 0, 6 ) ).Piece;
			c.That( Vector3.Dot( turned.Rotation.Up, pad.Rotation.Up ) > .9999f && MathF.Abs( Vector3.Dot( turned.Rotation.Forward, pad.Rotation.Forward ) ) < .001f, "six presses are a quarter turn on the slope" );
			c.That( pad.Rotation == Placing.At( course, Down( course, 25, 25, kind ), Editing.Holding( pad ) ).Piece.Rotation, "picked up as it lay" );
		}
		c.That( Placing.At( course, Down( course, 25, 25, PieceKind.Boombox ), new( PieceKind.Boombox ) ).Problem != null, "a boombox needs a level spot" );

		// Chains: pitch, side by side, and up a ramp.
		course = World();
		int first = Put( c, course, Down( course, 0, 0, PieceKind.BoostStrip ), new( PieceKind.BoostStrip ), "strip" );
		int second = Put( c, course, Down( course, 30, 5, PieceKind.BoostStrip ), new( PieceKind.BoostStrip, 1 ), "second strip" );
		var a = course.Find( first ).Value;
		var b = course.Find( second ).Value;
		c.That( Close( b.Position - a.Position, new( 100, 0, 0 ) ) && a.Rotation == b.Rotation && b.Mount == 0, $"100 inch pitch {b.Position - a.Position}" );
		c.That( Close( Placing.At( course, Down( course, 5, 25, PieceKind.BoostStrip ), new( PieceKind.BoostStrip ) ).Piece.Position - a.Position, new( 0, 60, 0 ) ), "side by side" );
		c.That( Close( Placing.At( course, Down( course, 30, 5, PieceKind.BoostStrip ), new( PieceKind.BoostStrip ) ).Piece.Position - a.Position, new( 200, 0, 0 ) ), "past the end of the chain" );
		c.That( Close( Placing.At( course, Down( course, 210, 12, PieceKind.BoostStrip ), new( PieceKind.BoostStrip ) ).Piece.Position - a.Position, new( 200, 0, 0 ) ), "near enough snaps too" );
		Commit( course, Placing.Make( new[] { new Piece( -1, PieceKind.LongRamp, new( 225, 0, 0 ), Rotation.Identity ) } ) );
		var third = Placing.At( course, Down( course, 130, 5, PieceKind.BoostStrip ), new( PieceKind.BoostStrip ) );
		c.That( third.Piece.Mount == course.NextId - 1 && third.Piece.Rotation.Forward.z > .44f && course.Check( third.Change ) == null, $"the chain climbs the ramp: {third.Problem} {course.Check( third.Change )}" );

		// Surf bank: along it when facing along it. Walls for rebound.
		course = World();
		int bank = Put( c, course, Down( course, 0, 0, PieceKind.SurfBank ), new( PieceKind.SurfBank ), "bank" );
		var along = Placing.At( course, Down( course, 0, 0, PieceKind.BoostStrip ), new( PieceKind.BoostStrip, 1 ) ).Piece;
		c.That( along.Mount == bank && MathF.Abs( along.Rotation.Forward.y - 1 ) < .001f && MathF.Abs( along.Rotation.Up.z - .6247f ) < .001f, $"strip along a bank {along.Rotation.Forward} {along.Rotation.Up}" );
		int wall = course.NextId;
		Commit( course, Placing.Make( new[] { new Piece( -1, PieceKind.Block, new( 525, 25, 0 ), Rotation.Identity ), new Piece( -2, PieceKind.Block, new( 525, 25, 50 ), Rotation.Identity ) } ) );
		var plate = Placing.At( course, Ray( course, new( 300, 25, 64 ), new( 470, 25, 0 ), PieceKind.Rebound ), new( PieceKind.Rebound ) ).Piece;
		c.That( plate.Mount == wall && plate.Rotation.Up.x < -.99f && plate.Rotation.Forward.z > .99f, "rebound plate climbs onto the wall" );
	}

	static void Drags( Check c )
	{
		var course = World();
		Piece First( PieceKind kind, int q = 0 ) => Placing.At( course, Down( course, 10, 10, kind ), new( kind, q ) ).Piece;
		var block = First( PieceKind.Block );
		c.That( Placing.Counts( block, new( 10, -20, 0 ) ) == (0, 0), "a tap is one part" );
		c.That( Placing.Counts( block, new( 210, 0, 0 ) ) == (4, 0), "five blocks in a line" );
		var many = Placing.Counts( block, new( 9000, 9000, 0 ) );
		c.That( (Math.Abs( many.X ) + 1) * (Math.Abs( many.Y ) + 1) <= Placing.Limit, "never over the limit" );
		var huge = Placing.Counts( First( PieceKind.Block, 1 ), new( 700, -500, 0 ) );
		c.That( (Math.Abs( huge.X ) + 1) * (Math.Abs( huge.Y ) + 1) <= Placing.Limit, "nor when turned" );
		foreach ( var info in PieceInfo.All.Where( i => i.Structure || i.Kind == PieceKind.BoostStrip ) )
			for ( int q = 0; q < 4; q++ )
				foreach ( var drag in new Vector3[] { new( 640, 0, 0 ), new( -640, 0, 0 ), new( 0, 820, 0 ), new( 420, 430, 0 ), new( -400, -410, 0 ) } )
				{
					var one = Placing.At( course, Down( course, 10, 10, info.Kind ), new( info.Kind, q ) );
					var (x, y) = Placing.Counts( one.Piece, drag );
					var spots = Placing.Fill( course, one, x, y );
					var change = Placing.Settle( course, spots, null, out var problem );
					c.That( problem == null && spots.Count == (Math.Abs( x ) + 1) * (Math.Abs( y ) + 1) && change?.Added.Length == spots.Count && spots.Count <= Placing.Limit, $"drag {info.Name} {q} {drag}: {problem} {spots.Count} {change?.Added.Length}" );
				}
		var ramp = new Spot( First( PieceKind.LongRamp ) );
		var run = Placing.Fill( course, ramp, 3, 0 );
		c.That( run.Count == 4 && Enumerable.Range( 1, 3 ).All( i => Close( Low( run[i].Piece ), High( run[i - 1].Piece ) ) ), "a ramp drag climbs without gaps" );
		var home = Placing.Fill( course, ramp, -3, 0 );
		c.That( home[3].Piece.Position.z == 0 && Close( Low( home[0].Piece ), High( home[1].Piece ) ), "dragged back it starts from the ground" );
		// A blocked cell is left out.
		Commit( course, Placing.Make( new[] { block with { Position = block.Position + Vector3.Forward * 100 } } ) );
		var keep = new bool[5];
		var some = Placing.Settle( course, Placing.Fill( course, new( block ), 4, 0 ), null, out var why, keep );
		c.That( why == null && some.Added.Length == 4 && !keep[2] && keep[3], "a line goes round what is there" );
	}

	static void Groups( Check c )
	{
		var course = World();
		Commit( course, Placing.Make( new[]
		{
			new Piece( -1, PieceKind.Deck, new( 0, 0, 0 ), Rotation.Identity ), new Piece( -1, PieceKind.LongRamp, new( 175, 0, 25 ), Rotation.Identity ),
			new Piece( -1, PieceKind.Block, new( -75, 75, 25 ), Placing.Quarter( 1 ) )
		} ) );
		Commit( course, new Change { Added = new[] { new Piece( -1, PieceKind.BoostStrip, new( 0, 0, 25 ), Rotation.FromYaw( 30 ).Normal, 1 ) } } );
		var pad = Placing.At( course, Down( course, 175, 0, PieceKind.JumpPad ), new( PieceKind.JumpPad ) );
		c.That( pad.Piece.Mount == 2, "pad on the ramp" );
		Commit( course, pad.Change );
		var set = course.WithMounted( new[] { 1, 2, 3 } ).OrderBy( p => p.Id ).ToArray();
		c.That( set.Length == 5, "whole set" );
		var pivot = Editing.Bounds( set ).Center.WithZ( 0 );
		var turned = set;
		for ( int i = 0; i < 4; i++ ) turned = Editing.Turned( turned, pivot, 1 );
		c.That( turned.Zip( set ).All( p => Close( p.First.Position, p.Second.Position, .001f ) && MathF.Abs( Quat( p.First.Rotation, p.Second.Rotation ) ) > .999999f ), "four turns return the set" );
		c.That( Editing.Turned( set, pivot, 4 ).SequenceEqual( set ), "exactly, from the originals" );
		var stay = Editing.Place( course, set, Down( course, 625, 425, PieceKind.Deck ), new( PieceKind.Deck ), false, out var problem );
		var move = Editing.Stamp( set, stay, false );
		c.That( problem == null && course.Check( move ) == null, $"move a set: {problem ?? course.Check( move )}" );
		c.That( stay.Zip( set ).All( p => p.First.Id == p.Second.Id && p.First.Mount == p.Second.Mount && Close( p.First.Position - stay[0].Position, p.Second.Position - set[0].Position, .01f ) ), "layout and IDs are kept" );
		c.That( OnGrid( Solids.Bounds( stay[0] ).Mins.x ) && OnGrid( Solids.Bounds( stay[0] ).Mins.y ) && stay[0].Position.z == 0, "back on the grid" );
		for ( int q = 0; q < 4; q++ )
		{
			var placed = Editing.Place( course, set, Down( course, 725, -525, PieceKind.Deck ), new( PieceKind.Deck, 0, q ), true, out problem );
			var copy = Editing.Stamp( set, placed, true );
			c.That( problem == null && course.Check( copy ) == null && copy.Removed.Length == 0, $"copy turned {q}: {problem ?? course.Check( copy )}" );
			c.That( copy.Added[3].Mount == copy.Added[0].Id && copy.Added[4].Mount == copy.Added[1].Id && copy.Added.All( p => p.Id < 0 ), "mounts follow the copy" );
			var b = Solids.Bounds( copy.Added[0] );
			c.That( OnGrid( b.Mins.x ) && OnGrid( b.Mins.y ), $"turned set stays on the grid {b.Mins}" );
		}
		// One part with things fixed to it uses the full snapping.
		var ramp = course.WithMounted( new[] { 2 } ).ToArray();
		var single = Editing.Place( course, ramp, Down( course, -600, 330, PieceKind.LongRamp ), Editing.Holding( ramp[0] ) with { Quarters = 1 }, false, out problem );
		c.That( problem == null && course.Check( Editing.Stamp( ramp, single, false ) ) == null && Close( single[0].Rotation.Inverse * (single[1].Position - single[0].Position), ramp[1].Position - ramp[0].Position, .01f ), "a pad rides along with its ramp" );
		Commit( course, Editing.Stamp( set, Editing.Place( course, set, Down( course, 725, -525, PieceKind.Deck ), new( PieceKind.Deck, 0, 1 ), true, out _ ), true ) );
		c.That( course.Pieces.Count == 10 && course.Check( Editing.Remove( course, new[] { 1 } ) ) == null && Editing.Remove( course, new[] { 1 } ).Removed.Length == 2, "remove takes the mounted parts" );
		c.That( Editing.Range( course, new( -100, -100, 0 ), new( 240, 90, 0 ) ).Count == 5, "box range" );
	}

	static float Quat( Rotation a, Rotation b ) => a.x * b.x + a.y * b.y + a.z * b.z + a.w * b.w;

	static void Brushes( Check c )
	{
		var course = World();
		Commit( course, Placing.Make( new[] { new Piece( -1, PieceKind.Deck, new( 300, 0, 0 ), Rotation.Identity ), new Piece( -2, PieceKind.Deck, new( -300, 0, 100 ), Rotation.Identity ) } ) );
		var man = new[] { new BBox( new Vector3( -16, 300, 0 ), new Vector3( 16, 332, 72 ) ) };
		Change all = null;
		void Dab( GroundTool tool, Vector3 at, float radius, float level = 0 )
		{
			var edits = Grading.Brush( course, tool, at, radius, level, man );
			if ( edits.Length == 0 ) return;
			var change = new Change { Terrain = edits };
			c.That( course.Check( change ) == null, $"{tool} passes: {course.Check( change )}" );
			foreach ( var e in edits )
			{
				int x = e.Vertex % (course.Ground.Cells + 1), y = e.Vertex / (course.Ground.Cells + 1);
				var (low, high) = course.VertexRange( x, y );
				float h = course.Ground.Base( x, y ) + e.After * Ground.Step;
				c.That( h >= low - .01f && h <= high + .01f, "inside its range" );
			}
			course.Apply( change );
			all = all == null ? change : Grading.Merge( all, change );
		}
		for ( int i = 0; i < 40; i++ ) Dab( GroundTool.Raise, new( 0, 0, 0 ), 600 );
		var g = course.Ground;
		c.That( g.HeightAt( 0, 0 ) > 400 && g.HeightAt( 300, 0 ) == 0 && g.HeightAt( -300, 0 ) is > 50 and <= 98, $"rises, but not through builds: {g.HeightAt( 0, 0 )} {g.HeightAt( 300, 0 )} {g.HeightAt( -300, 0 )}" );
		c.That( g.HeightAt( 0, 316 ) < 1, "nor under a player" );
		for ( int i = 0; i < 80; i++ ) Dab( GroundTool.Flatten, new( 0, 0, 0 ), 300, 130 );
		c.That( g.HeightAt( 0, 0 ) == 130 && g.HeightAt( 100, 0 ) == 130, $"flatten arrives {g.HeightAt( 100, 0 )}" );
		c.That( course.Check( all.Inverse() ) == null, $"a whole stroke undoes: {course.Check( all.Inverse() )}" );
		for ( int i = 0; i < 400; i++ ) Dab( GroundTool.Restore, new( 0, 0, 0 ), 600 );
		c.That( g.Edits.Count == 0, $"restore returns to the preset ({g.Edits.Count} left)" );
		c.That( Grading.Brush( course, GroundTool.Lower, new( 40, 40, 0 ), 1, 0 ).Length > 0, "the smallest brush still digs" );
	}
}
