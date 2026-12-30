namespace Overshoot;

public enum RiderPart { Body, LeftArm, RightArm, LeftLeg, RightLeg, Pack }

/// <summary>Meshes for every character except the crew suit, which is imported. Limbs have their joint at the origin
/// and hang down. The body and what is on its back stand on Z 0.</summary>
public static class RiderShapes
{
	static readonly Color32 Orange = new( 236, 104, 44, 255 ), Brick = new( 196, 78, 58, 255 ), Moss = new( 158, 178, 92, 255 );
	static readonly Color32 Ink = new( 22, 32, 38, 255 ), White = new( 255, 246, 224, 255 );

	/// <summary>One level of a stack: an eight-sided outline of half size X by Y, and the paint up to the next level.</summary>
	readonly record struct Ring( float Z, float X, float Y, Color32 Tint, float Shift = 0, float Cut = 0 );

	static Ring Round( float z, float r, Color32 tint, float shift = 0 ) => new( z, r, r, tint, shift, r * .586f );

	/// <summary>Levels from bottom to top, with a lid on both ends.</summary>
	static void Stack( Facets f, Transform pose, params Ring[] rings )
	{
		var levels = rings.Select( r => Facets.Clipped( r.Shift, 0, r.X, r.Y, r.Cut > 0 ? r.Cut : .42f * MathF.Min( r.X, r.Y ) )
			.Select( p => pose.PointToWorld( new Vector3( p.x, p.y, r.Z ) ) ).ToArray() ).ToArray();
		for ( int i = 0; i + 1 < rings.Length; i++ )
			for ( int k = 0; k < 8; k++ )
				Patch( f, rings[i].Tint, levels[i][k], levels[i][(k + 1) % 8], levels[i + 1][(k + 1) % 8], levels[i + 1][k] );
		Patch( f, rings[^1].Tint, levels[^1] );
		Patch( f, rings[0].Tint, levels[0].Reverse().ToArray() );
	}

	static void Stack( Facets f, params Ring[] rings ) => Stack( f, new Transform( Vector3.Zero ), rings );

	/// <summary>A flat convex face, a touch lighter on top and darker underneath.</summary>
	static void Patch( Facets f, Color32 tint, params Vector3[] ring )
	{
		var n = Vector3.Cross( ring[1] - ring[0], ring[2] - ring[0] ).Normal;
		int shade = (int)MathF.Round( (n.z > 0 ? 8 : 22) * n.z - 6 * MathF.Abs( n.y ) );
		for ( int i = 1; i + 1 < ring.Length; i++ ) f.Face( ring[0], ring[i], ring[i + 1], tint, shade );
	}

	/// <summary>A box with clipped edges.</summary>
	static void Block( Facets f, Vector3 centre, Vector3 half, Color32 tint, float cut = 1, Rotation? turn = null )
	{
		float x = half.x, y = half.y, z = half.z;
		Stack( f, new Transform( centre, turn ?? Rotation.Identity ), new Ring( -z, x - cut, y - cut, tint, 0, cut ), new Ring( -z + cut, x, y, tint, 0, cut ),
			new Ring( z - cut, x, y, tint, 0, cut ), new Ring( z, x - cut, y - cut, tint, 0, cut ) );
	}

	/// <summary>A pose whose Z runs from one point towards another.</summary>
	static Transform Along( Vector3 from, Vector3 to ) => new( from, Rotation.LookAt( to - from ) * Rotation.FromPitch( 90 ) );

	static void Rod( Facets f, Vector3 from, Vector3 to, float r, Color32 tint, float end = 0 ) =>
		Stack( f, Along( from, to ), Round( 0, r, tint ), Round( (to - from).Length, end > 0 ? end : r, tint ) );

	/// <summary>A round eye that looks along the given way. The pupil sits a little inwards.</summary>
	static void Eye( Facets f, Vector3 at, Vector3 way, float r, Vector3 look = default )
	{
		Stack( f, Along( at, at + way ), Round( 0, r, White ), Round( 1.1f, r, White ), Round( 1.6f, r * .82f, White ) );
		Stack( f, Along( at + look, at + look + way ), Round( 1.4f, r * .5f, Ink ), Round( 1.95f, r * .46f, Ink ) );
	}

	/// <summary>A boot standing on the given height: sole, foot with a high toe, and a shaft up to the ankle.</summary>
	static void Boot( Facets f, float floor, float heel, float toe, float half, float high, Color32 tint, Color32 sole, Color32 cuff )
	{
		float middle = (toe - heel) / 2, length = (toe + heel) / 2;
		Stack( f, new Ring( floor, length - .4f, half - .3f, sole, middle, 1.8f ), new Ring( floor + 2.2f, length, half, sole, middle, 1.8f ) );
		Stack( f, new Ring( floor + 2.2f, length - .5f, half - .4f, tint, middle, 2 ), new Ring( floor + 5, length - .6f, half - .4f, tint, middle - .1f, 2.2f ),
			new Ring( floor + 7.6f, length - 2.6f, half - 1.4f, tint, middle - .8f, 2 ) );
		Stack( f, new Ring( floor + 5, heel - .4f, half - .6f, tint, 0, 1.6f ), new Ring( floor + high - 2, heel - .6f, half - .6f, cuff, 0, 1.6f ),
			new Ring( floor + high, heel - .6f, half - .6f, cuff, 0, 1.6f ) );
	}

	static readonly Dictionary<(string, RiderPart), Facets> made = new();

	/// <summary>Null when a character has no such part, or is imported.</summary>
	public static Facets Make( RiderLook look, RiderPart part )
	{
		if ( made.TryGetValue( (look.Key, part), out var old ) ) return old;
		var f = new Facets();
		int side = part is RiderPart.RightArm or RiderPart.RightLeg ? -1 : 1;
		bool arm = part is RiderPart.LeftArm or RiderPart.RightArm, leg = part is RiderPart.LeftLeg or RiderPart.RightLeg;
		switch ( look.Key )
		{
			case "cone": if ( arm ) ConeArm( f, side ); else if ( leg ) ConeLeg( f ); else if ( part == RiderPart.Body ) ConeBody( f ); break;
			case "stork": if ( arm ) StorkWing( f, side ); else if ( leg ) StorkLeg( f ); else if ( part == RiderPart.Body ) StorkBody( f ); break;
			case "stereo": if ( arm ) StereoArm( f, side ); else if ( leg ) StereoLeg( f ); else if ( part == RiderPart.Body ) StereoBody( f ); break;
			case "snail": if ( arm ) SnailArm( f, side ); else if ( leg ) SnailLeg( f ); else if ( part == RiderPart.Body ) SnailBody( f ); else SnailShell( f ); break;
		}
		return made[(look.Key, part)] = f.Vertices.Count == 0 ? null : f;
	}

	// ---- A road worker with a traffic cone pulled down to the elbows

	static void ConeBody( Facets f )
	{
		Stack( f, new Ring( 22, 5.4f, 7, Kit.Slate ), new Ring( 25, 6.6f, 8.4f, Kit.Slate ), new Ring( 28, 6.8f, 8.6f, Kit.Lamp ),
			new Ring( 31.5f, 6.8f, 8.6f, Kit.Ivory ), new Ring( 34, 6.8f, 8.6f, Kit.Lamp ), new Ring( 40, 6.6f, 8.4f, Kit.Lamp ) );
		Stack( f, new Ring( 38, 14, 14, Orange, 0, 3.4f ), new Ring( 39, 15, 15, Orange, 0, 3.4f ), new Ring( 41, 15, 15, Orange, 0, 3.4f ), new Ring( 41.8f, 14.2f, 14.2f, Orange, 0, 3.4f ) );
		float R( float z ) => 12 - (z - 41.8f) * .225f;
		Stack( f, Round( 41.8f, R( 41.8f ), Orange ), Round( 60, R( 60 ), White ), Round( 68, R( 68 ), Orange ), Round( 73, R( 73 ), White ), Round( 78, R( 78 ), Orange ), Round( 84, R( 84 ), Orange ) );
		foreach ( int s in new[] { -1, 1 } ) Eye( f, new Vector3( 8.6f, s * 4, 52.5f ), new Vector3( 1, s * .12f, .2f ), 3.5f, new Vector3( 0, -s * .7f, -.2f ) );
	}

	static void ConeArm( Facets f, int side )
	{
		Stack( f, new Ring( -14, 3, 3, Kit.Lamp, 0, 1 ), new Ring( -12.6f, 3.4f, 3.4f, Kit.Lamp, 0, 1 ), new Ring( -3, 3.4f, 3.4f, Kit.Lamp, 0, 1 ), new Ring( 1.6f, 2.4f, 2.4f, Kit.Lamp ) );
		Block( f, new Vector3( .4f, 0, -17.2f ), new Vector3( 4, 3.7f, 3.9f ), Kit.Frame, 1.4f );
		Block( f, new Vector3( 3.6f, -side * 2, -16.2f ), new Vector3( 1.5f, 1.5f, 2.3f ), Kit.Frame, .6f );
	}

	static void ConeLeg( Facets f )
	{
		Stack( f, new Ring( -18, 3.7f, 3.7f, Kit.Slate ), new Ring( 0, 4.2f, 4.2f, Kit.Slate ), new Ring( 2, 3, 3, Kit.Slate ) );
		Boot( f, -26, 5, 8.6f, 4.9f, 11, Kit.Amber, Kit.Rubber, Kit.Frame );
	}

	// ---- A stork in rubber boots, which cannot fly

	static void StorkBody( Facets f )
	{
		Stack( f, new Ring( 37, 4.6f, 5.4f, Kit.Ivory, -1 ), new Ring( 40.5f, 8, 7.8f, Kit.Ivory ), new Ring( 47, 10, 8.9f, Kit.Ivory ), new Ring( 54, 9.6f, 8.6f, Kit.Ivory, .4f ),
			new Ring( 60, 6.6f, 6.4f, Kit.Ivory, 1.6f ), new Ring( 63, 3.6f, 3.8f, Kit.Ivory, 2.6f ) );
		// Neck, scarf and head.
		Stack( f, new Ring( 61, 3.3f, 3.1f, Kit.Ivory, 2.6f ), new Ring( 72, 2.9f, 2.7f, Kit.Ivory, 3.6f ) );
		Stack( f, new Ring( 61.4f, 5, 5, Brick, 2.6f ), new Ring( 62.6f, 5.7f, 5.7f, Brick, 2.6f ), new Ring( 65, 4.8f, 4.8f, Brick, 2.8f ) );
		Block( f, new Vector3( -7.4f, 3, 63 ), new Vector3( 5.6f, 1.9f, 1 ), Brick, .5f, Rotation.FromPitch( -16 ) * Rotation.FromYaw( -12 ) );
		Stack( f, new Ring( 69.5f, 4.4f, 4, Kit.Ivory, 4.2f ), new Ring( 72, 6, 5.4f, Kit.Ivory, 4.2f ), new Ring( 77.4f, 5.8f, 5.2f, Ink, 4 ), new Ring( 80.4f, 3.6f, 3.4f, Ink, 3 ) );
		// The beak hangs a little and opens at the tip of nothing much.
		Stack( f, new Transform( new Vector3( 8.4f, 0, 74 ), Rotation.FromPitch( 100 ) ), new Ring( 0, 2.9f, 2.9f, Kit.Amber ), new Ring( 5, 2.4f, 2.2f, Kit.Amber ), new Ring( 17, .7f, .7f, Kit.Amber ) );
		foreach ( int s in new[] { -1, 1 } ) Eye( f, new Vector3( 6, s * 4.3f, 75.4f ), new Vector3( .45f, s, .1f ), 2.6f, new Vector3( .5f, 0, 0 ) );
		// Crest and tail.
		Block( f, new Vector3( -5.4f, 0, 79 ), new Vector3( 5.4f, 1.2f, 1.6f ), Ink, .5f, Rotation.FromPitch( 12 ) );
		Block( f, new Vector3( -4, 0, 75.4f ), new Vector3( 4.4f, 1.2f, 1.4f ), Ink, .5f, Rotation.FromPitch( -14 ) );
		foreach ( int s in new[] { -1, 0, 1 } )
			Block( f, new Vector3( -12.4f, s * 3.6f, 47.6f - MathF.Abs( s ) ), new Vector3( 6.4f, 2, 1.5f ), s == 0 ? Kit.Frame : Ink, .7f, Rotation.FromYaw( -s * 14 ) * Rotation.FromPitch( 24 ) );
	}

	static void StorkWing( Facets f, int side )
	{
		Stack( f, new Ring( -14, 4.8f, 1.6f, Kit.Ivory, 0, 1.2f ), new Ring( -12, 5, 1.9f, Kit.Ivory, 0, 1.2f ), new Ring( -2, 4.4f, 1.9f, Kit.Ivory, 0, 1.2f ), new Ring( 1.8f, 2.6f, 1.4f, Kit.Ivory, 0, .9f ) );
		// Three long feathers make the hand.
		for ( int i = 0; i < 3; i++ )
			Stack( f, new Ring( -25 + i * 2.6f, 1, 1, Ink, 3.3f - i * 3.3f, .4f ), new Ring( -23.4f + i * 2.6f, 1.6f, 1.5f, Ink, 3.3f - i * 3.3f, .5f ), new Ring( -12, 1.6f, 1.6f, Ink, 3.3f - i * 3.3f, .5f ) );
	}

	static void StorkLeg( Facets f )
	{
		Stack( f, new Ring( -9, 2.6f, 2.6f, Kit.Ivory ), new Ring( -6, 3.8f, 3.6f, Kit.Ivory ), new Ring( 1.5f, 3.4f, 3.2f, Kit.Ivory ) );
		Stack( f, Round( -32, 1.6f, Kit.Amber ), Round( -8, 1.6f, Kit.Amber ) );
		Block( f, new Vector3( 0, 0, -18.6f ), new Vector3( 2.4f, 2.4f, 2 ), Kit.Amber, .8f );
		Boot( f, -42, 4.4f, 8.4f, 4.1f, 13, Kit.Marine, Kit.Rubber, Kit.Mint );
	}

	// ---- Somebody whose head is a stereo, with the batteries on the back

	static void StereoBody( Facets f )
	{
		Stack( f, new Ring( 23, 5, 6.6f, Kit.Frame ), new Ring( 26, 5.8f, 7.6f, Kit.Frame ), new Ring( 29, 6, 7.8f, Kit.Slate ), new Ring( 44, 5.8f, 8, Kit.Slate ), new Ring( 49.5f, 4, 5, Kit.Slate ) );
		Stack( f, Round( 49, 3.4f, Kit.Frame ), Round( 55, 3.4f, Kit.Frame ) );
		// The case.
		Block( f, new Vector3( 0, 0, 63 ), new Vector3( 7, 19, 9.6f ), Brick, 1.8f );
		Block( f, new Vector3( 6.6f, 0, 63 ), new Vector3( 1, 17.2f, 7.8f ), Kit.Ivory, .6f );
		foreach ( int s in new[] { -1, 1 } )
		{
			var at = new Vector3( 7.4f, s * 10, 62.6f );
			var out_ = Vector3.Forward;
			Stack( f, Along( at, at + out_ ), Round( 0, 6.6f, Kit.Frame ), Round( .9f, 6.6f, Kit.Frame ), Round( 1.3f, 6, Kit.Frame ) );
			Stack( f, Along( at, at + out_ ), Round( 1.2f, 4.9f, White ), Round( 1.7f, 4.9f, White ) );
			Stack( f, Along( at + new Vector3( 0, -s * .9f, .3f ), at + new Vector3( 1, -s * .9f, .3f ) ), Round( 1.6f, 2.5f, Ink ), Round( 2.4f, 2.1f, Ink ) );
		}
		// The tape door is the mouth, with keys above it.
		Block( f, new Vector3( 7.8f, 0, 59.6f ), new Vector3( .9f, 3, 2.7f ), Ink, .5f );
		Block( f, new Vector3( 8.5f, 0, 60.9f ), new Vector3( .5f, 2.2f, .7f ), White, .2f );
		foreach ( int i in new[] { -1, 0, 1 } ) Block( f, new Vector3( 7.8f, i * 2, 67.6f ), new Vector3( .7f, .75f, 1 ), i == 0 ? Kit.Lamp : Kit.Marine, .2f );
		// Handle and aerial.
		foreach ( int s in new[] { -1, 1 } ) Block( f, new Vector3( 0, s * 11, 75 ), new Vector3( 1.7f, 1.5f, 4 ), Kit.Frame, .5f );
		Block( f, new Vector3( 0, 0, 78.2f ), new Vector3( 1.9f, 12.4f, 1.5f ), Kit.Frame, .6f );
		Rod( f, new Vector3( -3.4f, 16, 71 ), new Vector3( -8, 23.5f, 85 ), .7f, Kit.Steel );
		Block( f, new Vector3( -8.2f, 23.8f, 85.6f ), new Vector3( 1.4f, 1.4f, 1.4f ), Kit.Lamp, .5f );
		// Batteries.
		foreach ( int s in new[] { -1, 1 } )
			Stack( f, new Transform( new Vector3( -8.4f, s * 4, 0 ) ), Round( 29, 3.7f, Kit.Frame ), Round( 40, 3.7f, Kit.Amber ), Round( 45.4f, 3.7f, Kit.Steel ), Round( 45.5f, 1.6f, Kit.Steel ), Round( 47, 1.6f, Kit.Steel ) );
		Block( f, new Vector3( -8.4f, 0, 35 ), new Vector3( 4.1f, 8, 1 ), Kit.Steel, .4f );
	}

	static void StereoArm( Facets f, int side )
	{
		Stack( f, new Ring( -16, 2.3f, 2.3f, Kit.Slate ), new Ring( -7, 3, 3, Kit.Slate ), new Ring( -5.6f, 3.3f, 3.3f, Kit.Slate, 0, 1 ), new Ring( .6f, 3.3f, 3.3f, Kit.Slate, 0, 1 ), new Ring( 2.6f, 2, 2, Kit.Slate ) );
		Block( f, new Vector3( .3f, 0, -18.6f ), new Vector3( 3.7f, 3.4f, 3.7f ), Kit.Ivory, 1.3f );
		Block( f, new Vector3( 3.2f, -side * 1.8f, -17.6f ), new Vector3( 1.4f, 1.4f, 2.1f ), Kit.Ivory, .5f );
	}

	static void StereoLeg( Facets f )
	{
		Stack( f, new Ring( -20, 3.1f, 3.1f, Kit.Frame ), new Ring( 0, 3.7f, 3.8f, Kit.Frame ), new Ring( 2, 2.6f, 2.8f, Kit.Frame ) );
		Boot( f, -27, 4.8f, 9.4f, 4.7f, 9, Brick, Kit.Ivory, Kit.Ivory );
	}

	// ---- A snail that found a spare buggy wheel

	static void SnailBody( Facets f )
	{
		Stack( f, new Ring( 11, 6.4f, 8.6f, Moss, -1 ), new Ring( 15, 9.4f, 11.2f, Moss, -.6f ), new Ring( 23, 10, 11.4f, Moss, 0 ), new Ring( 34, 8.6f, 9.6f, Moss, .8f ), new Ring( 47, 7.6f, 8.6f, Moss, 2.6f ),
			new Ring( 53, 7, 8.4f, Moss, 3.4f ), new Ring( 56, 4.6f, 5.8f, Moss, 3.2f ) );
		// Belly plates.
		for ( int i = 0; i < 4; i++ )
		{
			float z = 16.6f + i * 6;
			Block( f, new Vector3( (i == 3 ? 8.4f : 9.4f) - i * .1f, 0, z ), new Vector3( 1.4f, 7.4f - i * .6f, 2.5f ), Kit.Ivory, .8f );
		}
		// A wide mouth, and eyes on stalks.
		Block( f, new Vector3( 10.1f, 0, 47 ), new Vector3( .7f, 4.4f, .8f ), Ink, .3f );
		foreach ( int s in new[] { -1, 1 } )
		{
			Block( f, new Vector3( 10, s * 4.8f, 48.2f ), new Vector3( .7f, .8f, 1.3f ), Ink, .3f );
			var foot = new Vector3( 4, s * 4.4f, 53 );
			var ball = new Vector3( 7, s * 9, 69 );
			Rod( f, foot, ball, 2.3f, Moss, 1.7f );
			Stack( f, new Transform( ball ), Round( -4, 2.6f, White ), Round( -1.8f, 4.6f, White ), Round( 1.8f, 4.6f, Moss ), Round( 4.4f, 2.8f, Moss ) );
			Stack( f, Along( ball + new Vector3( 4.2f, -s * .8f, -.2f ), ball + new Vector3( 5.2f, -s * .8f, -.2f ) ), Round( 0, 2, Ink ), Round( .9f, 1.8f, Ink ) );
		}
	}

	/// <summary>The same tyre and hub as the buggy's, with the coil painted on.</summary>
	static void SnailShell( Facets f )
	{
		var hub = new Vector3( -15, 0, 35 );
		const int n = 12;
		const float radius = 16.5f, half = 6.4f;
		Vector3 P( float i, float r, float y ) => hub + new Vector3( r * MathF.Cos( i * MathF.Tau / n ), y, r * MathF.Sin( i * MathF.Tau / n ) );
		for ( int i = 0; i < n; i++ )
		{
			f.Quad( P( i, radius, half - 1.6f ), P( i + 1, radius, half - 1.6f ), P( i + 1, radius, 1.6f - half ), P( i, radius, 1.6f - half ), Kit.Rubber, i % 2 == 0 ? 18 : -2 );
			foreach ( int s in new[] { -1, 1 } )
			{
				var (a, b) = s > 0 ? (i + 1, i) : (i, i + 1);
				void Band( float r0, float y0, float r1, float y1, Color32 tint, int shade ) =>
					f.Quad( P( a, r0, y0 * s ), P( b, r0, y0 * s ), P( b, r1, y1 * s ), P( a, r1, y1 * s ), tint, shade );
				Band( radius, half - 1.6f, radius - 1.8f, half, Kit.Rubber, 8 );
				Band( radius - 1.8f, half, 11.4f, half, Kit.Rubber, 3 );
				Band( 11.4f, half, 11, half + .5f, Kit.Amber, -14 );
				var mid = hub + new Vector3( 0, (half + .5f) * s, 0 );
				f.Face( mid, P( a, 11, (half + .5f) * s ), P( b, 11, (half + .5f) * s ), Kit.Amber );
			}
		}
		const int turns = 22;
		foreach ( int s in new[] { -1, 1 } )
			for ( int i = 0; i < turns; i++ )
			{
				float R( int k ) => 9.6f - 8.4f * k / turns;
				float W( int k ) => 2.3f - 1.1f * k / turns;
				float y = (half + .75f) * s, low = (half + .4f) * s;
				Vector3 a = P( i, R( i ), y ), b = P( i + 1, R( i + 1 ), y ), c = P( i + 1, MathF.Max( .1f, R( i + 1 ) - W( i + 1 ) ), y ), d = P( i, R( i ) - W( i ), y );
				if ( s > 0 ) f.Quad( b, a, d, c, Kit.Frame );
				else f.Quad( a, b, c, d, Kit.Frame );
			}
	}

	static void SnailArm( Facets f, int side )
	{
		Stack( f, new Ring( -11.5f, 3, 3, Moss, 0, 1 ), new Ring( -9.6f, 3.4f, 3.4f, Moss, 0, 1 ), new Ring( -1.6f, 3.4f, 3.4f, Moss, 0, 1 ), new Ring( 1.8f, 2.2f, 2.2f, Moss ) );
		Block( f, new Vector3( .4f, 0, -14.4f ), new Vector3( 3.9f, 3.6f, 3.7f ), Kit.Marine, 1.4f );
		Block( f, new Vector3( 3.4f, -side * 2, -13.4f ), new Vector3( 1.5f, 1.4f, 2.1f ), Kit.Marine, .5f );
	}

	static void SnailLeg( Facets f )
	{
		Stack( f, new Ring( -11, 3.8f, 3.8f, Moss ), new Ring( 1, 4.4f, 4.4f, Moss ), new Ring( 3, 3.2f, 3.2f, Moss ) );
		Boot( f, -17, 5.4f, 8.8f, 5.2f, 9, Kit.Marine, Kit.Rubber, Kit.Amber );
	}

	// ---- Numbers

	public const string PatchPaint = "materials/default/vertex_color.vmat";

	/// <summary>High-contrast enamel patches identify each player from front, rear and side, even without colour.</summary>
	public static Facets Number( int slot )
	{
		var paint = slot switch
		{
			0 => new Color32( 255, 183, 54, 255 ),
			1 => new Color32( 61, 228, 255, 255 ),
			2 => new Color32( 171, 237, 75, 255 ),
			_ => new Color32( 255, 106, 153, 255 )
		};
		var ink = new Color32( 16, 25, 32, 255 );
		var f = new Facets();
		void Rect( float x, float y, float z, float w, float h, Color32 color ) =>
			f.Quad( new( x, y - w, z - h ), new( x, y + w, z - h ), new( x, y + w, z + h ), new( x, y - w, z + h ), color );
		Rect( 0, 0, 0, 2.15f, 2.65f, ink );
		Rect( .04f, 0, 0, 1.98f, 2.47f, paint );
		var digit = slot switch
		{
			0 => "010110010010111", 1 => "111001111100111",
			2 => "111001111001111", _ => "101101111001001"
		};
		for ( int i = 0; i < digit.Length; i++ )
			if ( digit[i] == '1' ) Rect( .08f, (i % 3 - 1) * .84f, (2 - i / 3) * .76f, .42f, .38f, ink );
		return f;
	}
}
