using Overshoot;

/// <summary>Overhead camera math, the working height, dropping in, and what friends are sent.</summary>
public static class OverheadChecks
{
	static readonly Vector2 Screen = new( 1920, 1080 );

	public static void Run( Check c )
	{
		Lens( c );
		Eyes( c );
		Level( c );
		Land( c );
		Trip( c );
		Hostile( c );
		Pace( c );
	}

	/// <summary>Pixel of a world point, worked out the other way round from the ray.</summary>
	static Vector2 Pixel( OverheadLens lens, Vector3 p )
	{
		var v = p - lens.Eye;
		var turn = lens.Rotation;
		float half = MathF.Tan( OverheadLens.Fov * MathF.PI / 360 ), ahead = Vector3.Dot( v, turn.Forward );
		return new( (Vector3.Dot( v, turn.Right ) / ahead / half * Screen.y / Screen.x + 1) / 2 * Screen.x, (1 - Vector3.Dot( v, turn.Up ) / ahead / half) / 2 * Screen.y );
	}

	static void Lens( Check c )
	{
		var lens = new OverheadLens( new( 300, -200, 50 ), 30, 50, 1500 );
		var middle = OverheadLens.Through( lens.Eye, lens.Rotation, Screen / 2, Screen );
		c.That( (middle.Forward - lens.Rotation.Forward).Length < 1e-4f, "the middle of the screen looks straight ahead" );
		c.That( Vector3.DistanceBetween( middle.Position + middle.Forward * 1500, lens.Focus ) < .1f, "the middle ray meets the focus" );

		foreach ( var mouse in new Vector2[] { new( 200, 900 ), new( 1700, 300 ), new( 960, 700 ) } )
		{
			var ray = OverheadLens.Through( lens.Eye, lens.Rotation, mouse, Screen );
			// A point that is not on the focus plane, as on a deck or a hill.
			float t = (120 - ray.Position.z) / ray.Forward.z;
			var at = ray.Position + ray.Forward * t;
			c.That( (Pixel( lens, at ) - mouse).Length < .5f, "ray and projection agree" );
			foreach ( float notches in new[] { 1f, 5f, -4f, 40f, -40f } )
			{
				var goal = lens.Zoom( at, notches );
				c.That( (Pixel( goal, at ) - mouse).Length < 1, $"zoom {notches} holds the point under the mouse" );
				c.That( (Pixel( lens.Toward( goal, 14, .03f ), at ) - mouse).Length < 1, $"zoom {notches} holds it on the way" );
				c.That( goal.Distance is >= OverheadLens.Nearest and <= OverheadLens.Farthest, "zoom stays in range" );
			}
		}

		var high = lens.Orbit( new( 0, 100000 ) );
		c.Near( high.Pitch, OverheadLens.Highest, 0, "orbit stops short of straight down" );
		c.Near( lens.Orbit( new( 0, -100000 ) ).Pitch, OverheadLens.Lowest, 0, "orbit stops above the horizon" );
		c.That( high.Rotation.Up.WithZ( 0 ).Length > .9f, "looking down still has an up" );
		c.That( Vector3.DistanceBetween( lens.Orbit( new( 300, 80 ) ).Focus, lens.Focus ) == 0, "orbit keeps the focus" );

		var turned = lens;
		for ( int i = 0; i < 4; i++ )
		{
			var goal = turned.Turn( 1 );
			int frames = 0;
			while ( turned != goal && frames++ < 400 ) turned = turned.Toward( goal, 14, 1 / 60f );
			c.That( turned == goal && turned.Yaw == lens.Yaw + 90 * (i + 1), $"turn {i + 1} ends exactly a quarter on" );
			c.That( frames < 90, $"turn takes {frames} frames" );
		}
		c.That( (turned.Rotation.Forward - lens.Rotation.Forward).Length < 1e-4f, "four turns come home" );

		var forward = lens.Pan( new( 1, 0, 0 ), .1f );
		var step = Pixel( lens, forward.Focus );
		c.That( MathF.Abs( step.x - 960 ) < 1 && step.y < 540, "W goes up the screen" );
		step = Pixel( lens, lens.Pan( new( 0, 1, 0 ), .1f ).Focus );
		c.That( step.x < 960 && MathF.Abs( step.y - 540 ) < 1.5f, "A goes left" );
		float near = (lens.Pan( new( 1, 1, 0 ), 1 ).Focus - lens.Focus).Length, far = ((lens with { Distance = 6000 }).Pan( new( 1, 0, 0 ), 1 ).Focus - lens.Focus).Length;
		c.That( far > near * 3, "panning is faster from further away" );
		c.Near( near, (lens.Pan( new( 1, 0, 0 ), 1 ).Focus - lens.Focus).Length, .1f, "diagonals are no faster" );
		c.That( (lens with { Focus = new( 99999, -99999, 5 ) }).Within( 8000 ).Focus == new Vector3( 8000, -8000, 5 ), "the focus stays over the course" );
	}

	static Course Flat() => new( new WorldPreset { Key = "flat", Name = "Flat", Cells = 40, Height = ( x, y ) => x > 1000 ? 300 : 0 } );
	static Piece At( int id, PieceKind kind, Vector3 at ) => new( id, kind, at, Rotation.Identity );

	static void Eyes( Check c )
	{
		var course = Flat();
		course.Apply( new Change { Added = new[] { At( 1, PieceKind.Deck, new( 0, 0, 200 ) ), At( 2, PieceKind.Deck, new( 0, 0, 260 ) ) } } );
		c.That( OverheadLens.Clear( course, new( -500, 0, 400 ) ) == new Vector3( -500, 0, 400 ), "a clear eye does not move" );
		c.That( OverheadLens.Clear( course, new( 1500, 0, 100 ) ).z >= 339, "never under the ground" );
		var eye = OverheadLens.Clear( course, new( 0, 0, 210 ) );
		c.That( eye.z > 285 && !course.Near( BBox.FromPositionAndSize( eye, 30 ) ).Any(), "never inside a part" );
	}

	static void Level( Check c )
	{
		c.That( WorkLevel.Move( null, 0, 1, 6000 ) == 25, "first step up" );
		c.That( WorkLevel.Move( null, 30, 1, 6000 ) == 50, "the first layer above rough ground" );
		c.That( WorkLevel.Move( 25, 0, -1, 6000 ) == null, "back down to the ground" );
		c.That( WorkLevel.Move( null, 0, -1, 6000 ) == null, "no level under the ground" );
		c.That( WorkLevel.Move( 125, 0, 2, 6000 ) == 175, "always on a layer" );
		c.That( WorkLevel.Move( 100, 512, 1, 6000 ) == 525, "up from inside a hill" );
		c.That( WorkLevel.Move( 5975, 0, 4, 6010 ) == 6000, "stops at the ceiling" );
		c.That( WorkLevel.Move( -50, -120, -1, 6000 ) == -75, "works below zero" );
	}

	static void Land( Check c )
	{
		var course = Flat();
		var bank = At( 1, PieceKind.SurfBank, new( 0, 0, 0 ) );
		course.Apply( new Change { Added = new[] { bank, At( 2, PieceKind.Deck, new( -600, 0, 40 ) ) } } );
		c.That( Landing.Find( course, new( 400, 0, 0 ) ) is Vector3 a && a.x == 400 && a.z < 2, "open ground is used as it is" );
		c.That( Landing.Find( course, new( 20, 0, 150 ) ) is Vector3 b && MathF.Abs( b.x - 20 ) < 1 && b.z > 150 && Landing.Open( course, b ), "the face of a surf bank" );
		c.That( Landing.Find( course, new( -600, 0, 0 ) ) is Vector3 d && Landing.Open( course, d ), "under a low deck finds room" );
		c.That( Landing.Find( course, new( 400, 0, 0 ), _ => false ) == null, "no room anywhere" );
		c.That( !Landing.Open( course, new( 400, 0, -20 ) ) && !Landing.Open( course, new( 99999, 0, 50 ) ) && !Landing.Open( course, new( float.NaN, 0, 0 ) ), "never underground or off the course" );
	}

	static PresenceState Sample( int parts )
	{
		var tilt = (Rotation.FromYaw( 33 ) * Rotation.FromPitch( -51 )).Normal;
		return new()
		{
			Overhead = true, Eye = new( -8123.4f, 11999.9f, 6001.3f ), Yaw = -47.3f, Pitch = 61.7f, Look = new( 12.25f, -7999, 3 ), Hand = (byte)(PieceKind.LongRamp + 1),
			Parts = Enumerable.Range( 0, parts ).Select( i => i % 4 == 3
				? new Piece( 0, PieceKind.BoostStrip, new( i * 100 - 7000.3f, 5, 80.7f ), i % 8 == 3 ? tilt : new Rotation( -tilt.x, -tilt.y, -tilt.z, -tilt.w ) )
				: new Piece( 0, PieceKind.LongRamp, new( i * 150 - 7000, 50, i * 75 ), Placing.Quarter( i ) ) ).ToArray(),
			Count = parts, Held = Enumerable.Range( 1, parts ).Select( i => i * 997 ).ToArray(), Ring = new( 1, 2, 3 ), Radius = 350
		};
	}

	static void Trip( Check c )
	{
		foreach ( int n in new[] { 0, 1, 7, PresenceState.MaxParts } )
		{
			var a = Sample( n );
			var bytes = a.Encode();
			var b = PresenceState.Decode( bytes );
			c.That( b != null, $"{n} parts come back" );
			if ( b == null ) continue;
			c.That( bytes.Length <= 1200, $"{n} parts fit one packet: {bytes.Length}" );
			c.That( b.Overhead && b.Hand == a.Hand && b.Count == n && b.Radius == 350 && b.Held.SequenceEqual( a.Held ), "plain values" );
			c.That( (b.Eye - a.Eye).Length < .1f && (b.Look.Value - a.Look.Value).Length < .1f && (b.Ring.Value - a.Ring.Value).Length < .1f, "places" );
			c.That( (Rotation.From( b.Pitch, b.Yaw, 0 ).Forward - Rotation.From( a.Pitch, a.Yaw, 0 ).Forward).Length < .001f, "direction" );
			for ( int i = 0; i < n; i++ )
			{
				Piece p = a.Parts[i], q = b.Parts[i];
				c.That( p.Kind == q.Kind && (p.Position - q.Position).Length < .06f && (p.Rotation.Forward - q.Rotation.Forward).Length + (p.Rotation.Up - q.Rotation.Up).Length < .002f, $"part {i} keeps its pose" );
			}
			c.That( b.Encode().AsSpan().SequenceEqual( bytes ), "encoding again changes nothing" );
		}
		var nothing = PresenceState.Decode( PresenceState.Nothing.Encode() );
		c.That( nothing is { Overhead: false, Look: null, Hand: 0, Count: 0 } && nothing.Doing == "", "an idle player is a few bytes" );

		var many = Enumerable.Range( 0, 100 ).Select( i => At( -1 - i, PieceKind.Block, new( i * 50, 0, 0 ) ) ).ToArray();
		var (parts, bulk, count) = PresenceState.Pack( many );
		c.That( parts.Length == 0 && count == 100 && bulk is BBox box && box.Mins == new Vector3( -25, -25, 0 ) && box.Maxs == new Vector3( 4975, 25, 50 ), "a long line becomes one box" );
		var line = PresenceState.Decode( new PresenceState { Hand = 1, Parts = parts, Bulk = bulk, Count = count }.Encode() );
		c.That( line?.Count == 100 && line.Bulk != null && line.Doing == "Placing 100 × block", "the box and its count arrive" );
		c.That( PresenceState.Pack( many.Take( 64 ).ToArray() ) is { Bulk: null, Count: 64 }, "64 are still shown exactly" );
		c.That( Sample( 1 ).Doing == "Placing long ramp", "one part by name" );
		c.That( new PresenceState { Hand = PresenceState.Select, Held = new[] { 4 } }.Doing == "Moving a part", "moving" );
	}

	static void Hostile( Check c )
	{
		var good = Sample( 9 ).Encode();
		c.That( PresenceState.Decode( null ) == null && PresenceState.Decode( new byte[4] ) == null && PresenceState.Decode( new byte[5000] ) == null, "wrong sizes" );
		bool cut = true;
		for ( int i = 0; i < good.Length; i++ ) cut &= PresenceState.Decode( good.AsSpan( 0, i ) ) == null;
		c.That( cut, "every cut is refused" );
		c.That( PresenceState.Decode( good.Append( (byte)0 ).ToArray() ) == null, "extra bytes are refused" );
		var dice = new Random( 5 );
		bool sane = true;
		for ( int i = 0; i < 20000; i++ )
		{
			var bad = (byte[])good.Clone();
			for ( int k = 0; k < 1 + i % 6; k++ ) bad[dice.Next( bad.Length )] = (byte)dice.Next( 256 );
			if ( PresenceState.Decode( bad ) is not { } s ) continue;
			sane &= s.Parts.Length <= 64 && s.Held.Length <= 64 && s.Held.All( id => id > 0 ) && s.Eye.IsFinite && s.Look?.IsFinite != false && s.Radius <= 2000 && s.Doing != null;
			foreach ( var p in s.Parts )
			{
				var r = p.Rotation;
				sane &= p.Finite && PieceInfo.Known( p.Kind ) && MathF.Abs( r.x * r.x + r.y * r.y + r.z * r.z + r.w * r.w - 1 ) < .01f;
			}
		}
		c.That( sane, "noise never gives an impossible state" );
		c.That( PresenceState.Decode( new PresenceState { Look = new( float.NaN, float.PositiveInfinity, 1e30f ) }.Encode() ) is { } odd && odd.Look.Value.IsFinite, "odd numbers are tamed" );
	}

	static void Pace( Check c )
	{
		var pace = new PresencePace();
		byte[] idle = PresenceState.Nothing.Encode();
		c.That( pace.Next( idle, 0 ) == PresenceSend.None && pace.Next( idle, 100 ) == PresenceSend.None, "a player who does nothing sends nothing" );
		int motion = 0, final = 0;
		byte[] state = idle;
		void Tick( double now )
		{
			var send = pace.Next( state, now );
			if ( send == PresenceSend.Motion ) motion++;
			if ( send == PresenceSend.Final ) final++;
		}
		for ( int i = 0; i < 200; i++ )
		{
			state = new PresenceState { Look = new( i, 0, 0 ) }.Encode();
			Tick( 200 + i / 100.0 );
		}
		c.That( motion is > 18 and <= 25 && final == 0, $"two seconds of motion: {motion}" );
		motion = 0;
		for ( int i = 200; i < 800; i++ ) Tick( 200 + i / 100.0 );
		c.That( motion <= 1 && final == 1, $"then the last state once, for sure: {motion} {final}" );
		pace.Again();
		for ( int i = 800; i < 1000; i++ ) Tick( 200 + i / 100.0 );
		c.That( final == 2, "a newcomer gets it too" );
		c.That( PresencePace.Newer( 1, 0 ) && PresencePace.Newer( 3, 65530 ) && !PresencePace.Newer( 65530, 3 ) && !PresencePace.Newer( 7, 7 ), "sequence goes round" );
	}
}
