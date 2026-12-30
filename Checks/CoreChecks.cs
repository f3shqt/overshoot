using Overshoot;
public static class CoreChecks
{
	static Piece At( int id, PieceKind kind, float x, float y, float z, float yaw = 0, int mount = 0 ) => new( id, kind, new Vector3( x, y, z ), Rotation.FromYaw( yaw ), mount );
	static Change Add( params Piece[] p ) => new() { Added = p };

	public static void Run( Check c )
	{
		foreach ( var info in PieceInfo.All )
		{
			c.That( info.Kind == (PieceKind)info.Kind && PieceInfo.Of( info.Kind ) == info, $"catalogue order {info.Name}" );
			foreach ( var hull in info.Hulls )
				foreach ( var p in hull )
					c.That( MathF.Abs( p.x ) <= info.Size.x / 2 + .02f && MathF.Abs( p.y ) <= info.Size.y / 2 + .02f && p.z >= (info.Kind == PieceKind.BankedTurn ? -.51f : -.01f) && p.z <= info.Size.z + .02f, $"hull inside bounds {info.Name} {p}" );
		}
		var world = new WorldPreset { Key = "test", Cells = 40, Water = null };
		var course = new Course( world );
		void Commit( Change change ) => course.Apply( course.Number( change, 0 ) );

		var line = Add( At( -1, PieceKind.Block, 25, 25, 0 ), At( -2, PieceKind.Block, 75, 25, 0 ), At( -3, PieceKind.Wedge, 125, 25, 0 ) );
		c.That( course.Check( line ) == null, $"touching blocks are fine: {course.Check( line )}" );
		Commit( line );
		c.That( course.Pieces.Count == 3 && course.Pieces.Keys.Max() == 3, "three numbered parts" );
		c.That( course.Check( Add( At( -1, PieceKind.Block, 30, 25, 0 ) ) ) == "Blocked", "overlap is refused" );
		c.That( course.Check( Add( At( -1, PieceKind.Block, 25, 25, 50 ) ) ) == null, "stacking is fine" );
		c.That( course.Check( Add( At( 900, PieceKind.Block, 25, 225, 0 ) ) ) != null, "a client cannot invent an ID" );
		c.That( course.Check( Add( At( -1, PieceKind.Block, 1990, 25, 0 ) ) ) == "Out of bounds", "edge" );
		var man = new BBox( new Vector3( 209, 9, 0 ), new Vector3( 241, 41, 72 ) );
		c.That( course.Check( Add( At( -1, PieceKind.Block, 225, 25, 0 ) ), new[] { man } ) == "Someone is in the way", "never bury a player" );

		var strip = Add( At( -1, PieceKind.BoostStrip, 25, 25, 50, 0, 1 ) );
		c.That( course.Check( strip ) == null, $"strip on a block: {course.Check( strip )}" );
		Commit( strip );
		var block = course.Find( 1 ).Value;
		c.That( course.Check( new Change { Removed = new[] { block } } ) == "Something is fixed to that", "a base cannot vanish under its strip" );
		var set = course.WithMounted( new[] { 1 } );
		c.That( set.Count == 2, "the set takes its strip along" );
		var moved = new Change { Removed = set.ToArray(), Added = set.Select( p => p with { Position = p.Position + Vector3.Up * 100 + Vector3.Left * 200 } ).ToArray() };
		c.That( course.Check( moved ) == null, $"move keeps IDs: {course.Check( moved )}" );
		var decoded = Change.Decode( moved.Encode() );
		c.That( decoded != null && decoded.Added.SequenceEqual( moved.Added ) && decoded.Removed.SequenceEqual( moved.Removed ), "codec round trip" );
		course.Apply( decoded );
		c.That( course.Find( 1 )?.Position.z == 100, "moved" );
		c.That( course.Check( decoded.Inverse() ) == null, "undo is allowed" );
		course.Apply( decoded.Inverse() );
		c.That( course.Find( 1 ) == block, "undo restores the exact part" );
		for ( int i = 0; i < 400; i++ )
		{
			var bytes = moved.Encode();
			var r = new Random( i );
			for ( int j = 0; j < 4; j++ ) bytes[r.Next( bytes.Length )] = (byte)r.Next( 256 );
			course.Check( Change.Decode( bytes.AsSpan( 0, r.Next( bytes.Length + 1 ) ).ToArray() ) );
		}

		// Ground locks under a build and rises freely elsewhere.
		var g = course.Ground;
		int near = g.Index( 20, 20 ), far = g.Index( 5, 5 );
		c.That( course.Check( new Change { Terrain = new[] { new GroundEdit( near, 0, 80 ) } } ) == "A build is in the way", "ground under a build is locked" );
		c.That( course.Check( new Change { Terrain = new[] { new GroundEdit( far, 0, 80 ) } } ) == null, "open ground can rise" );
		course.Apply( new Change { Terrain = new[] { new GroundEdit( far, 0, 80 ) } } );
		c.Near( g.HeightAt( g.X( 5 ), g.X( 5 ) ), 20, .01f, "raised vertex" );
		var up = g.Sample( g.X( 5 ) + 50, g.X( 5 ) + 20, out var normal );
		c.That( up is > 5 and < 15 && normal.z < 1 && normal.x > 0, "slope sample" );

		// Pads
		var flat = Rotation.Identity;
		var v = Pads.Velocity( PieceKind.BoostStrip, flat, new Vector3( 300, 90, 0 ) );
		c.That( v.x == 560 && v.y == 90 && v.z == 0, "strip floor keeps sideways speed" );
		c.That( Pads.Velocity( PieceKind.BoostStrip, flat, new Vector3( 2200, 0, 0 ) ).x == 2200, "strip never slows" );
		c.That( Pads.Velocity( PieceKind.LaunchPad, flat, new Vector3( 900, 50, 0 ) ) == new Vector3( 1150, 50, 330 ), "faster approach carries" );
		var half = new Vector3( 16, 16, 36 );
		var pad = At( 1, PieceKind.BoostStrip, 0, 0, 0 );
		c.That( Pads.Contact( pad, new Vector3( -400, 0, 36 ), new Vector3( 400, 0, 36 ), flat, half ), "fast crossing cannot tunnel" );
		c.That( !Pads.Contact( pad, new Vector3( -400, 0, 80 ), new Vector3( 400, 0, 80 ), flat, half ), "jumping over does not fire" );
		// A strip fixed to a 45 degree face, box standing on it.
		var slope = Rotation.FromPitch( -45 );
		var tilted = new Piece( 1, PieceKind.BoostStrip, Vector3.Zero, slope );
		var stand = slope.Up * ((16 + 36) * .70711f + .5f);
		c.That( Pads.Contact( tilted, stand, stand, flat, half ), "contact on the real tangent" );

		c.That( PieceInfo.Of( PieceKind.BankedTurn ).Hulls.Length == BankedTurn.Arc * BankedTurn.Across * 2, "banked turn has no holes" );
		c.That( course.Check( Add( At( -1, PieceKind.Deck, -1000, -1000, 0 ), At( -2, PieceKind.BankedTurn, -1000, -1000, 25 ) ) ) == null, "banked turn sits on a deck" );
		foreach ( var (a, b, d) in BankedTurn.Faces() )
		{
			var n = Vector3.Cross( b - a, d - a ).Normal;
			c.That( n.z > .72f, $"banked turn stays walkable {n}" );
		}
	}
}

static class PitChecks
{
	public static void Run( Check c )
	{
		foreach ( var preset in Worlds.All )
		{
			var course = new Course( preset );
			float limit = MathF.Max( preset.KillZ, (preset.Water ?? float.MinValue) - 240 ) + 50;
			int bad = 0;
			for ( int x = 0; x <= course.Ground.Cells; x += 5 )
				for ( int y = 0; y <= course.Ground.Cells; y += 5 )
				{
					float low = course.VertexRange( x, y ).Low, natural = course.Ground.Base( x, y );
					if ( low > natural + .01f || low < MathF.Min( natural, limit ) - .01f ) bad++;
				}
			c.That( bad == 0, $"{preset.Key}: {bad} spots can be dug below the safe depth" );
		}
	}
}
