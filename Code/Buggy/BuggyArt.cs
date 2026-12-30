namespace Overshoot;

/// <summary>The buggy's mesh: 76 long, 44 wide and 47 high, standing on Z 0 with +X forward.
/// The body and one wheel are separate so that the wheels can spin, steer and ride the bumps.</summary>
public static class BuggyArt
{
	public const float AxleX = 23, AxleY = 17.2f, WheelRadius = 9.2f, WheelHalf = 4.8f;
	static readonly Color32 Seat = new( 38, 52, 60, 255 );
	static readonly Color32 Light = new( 255, 224, 160, 255 );
	static readonly Color32 Tail = new( 214, 84, 58, 255 );

	/// <summary>A box with every edge clipped.</summary>
	static void Soft( Facets f, Vector3 centre, Vector3 size, float cut, Color32 tint, Color32? top = null, Rotation? turn = null )
	{
		var pose = new Transform( centre, turn ?? Rotation.Identity );
		var h = size / 2;
		var i = h - cut;
		// One corner of the inset face on each axis.
		Vector3 P( int axis, int x, int y, int z ) => pose.PointToWorld( new Vector3(
			x * (axis == 0 ? h.x : i.x), y * (axis == 1 ? h.y : i.y), z * (axis == 2 ? h.z : i.z) ) );
		var lid = top ?? tint;
		void Face( Color32 c, int shade, params Vector3[] p )
		{
			var n = Vector3.Cross( p[1] - p[0], p[2] - p[0] );
			var middle = Vector3.Zero;
			foreach ( var q in p ) middle += q;
			if ( Vector3.Dot( n, middle / p.Length - centre ) < 0 ) Array.Reverse( p );
			if ( p.Length == 3 ) f.Face( p[0], p[1], p[2], c, shade );
			else f.Quad( p[0], p[1], p[2], p[3], c, shade );
		}
		foreach ( int s in new[] { -1, 1 } )
		{
			Face( tint, s > 0 ? 0 : -12, P( 0, s, -1, -1 ), P( 0, s, 1, -1 ), P( 0, s, 1, 1 ), P( 0, s, -1, 1 ) );
			Face( tint, -8, P( 1, -1, s, -1 ), P( 1, 1, s, -1 ), P( 1, 1, s, 1 ), P( 1, -1, s, 1 ) );
			Face( s > 0 ? lid : tint, s > 0 ? 6 : -24, P( 2, -1, -1, s ), P( 2, 1, -1, s ), P( 2, 1, 1, s ), P( 2, -1, 1, s ) );
			foreach ( int t in new[] { -1, 1 } )
			{
				Face( tint, -2, P( 0, s, t, -1 ), P( 0, s, t, 1 ), P( 1, s, t, 1 ), P( 1, s, t, -1 ) );
				Face( t > 0 ? lid : tint, t > 0 ? 12 : -16, P( 0, s, -1, t ), P( 0, s, 1, t ), P( 2, s, 1, t ), P( 2, s, -1, t ) );
				Face( t > 0 ? lid : tint, t > 0 ? 9 : -18, P( 1, -1, s, t ), P( 1, 1, s, t ), P( 2, 1, s, t ), P( 2, -1, s, t ) );
				foreach ( int u in new[] { -1, 1 } ) Face( u > 0 ? lid : tint, u > 0 ? 9 : -14, P( 0, s, t, u ), P( 1, s, t, u ), P( 2, s, t, u ) );
			}
		}
	}

	/// <summary>A lamp face looking along +X or -X.</summary>
	static void Lamp( Facets f, float x, float y, float z, float radius, float thick, int way, Color32 rim, Color32 glass )
	{
		Vector3 P( float a, float r, float d ) => new( x + way * d, y + r * MathF.Cos( a ), z + r * MathF.Sin( a ) );
		const int n = 8;
		for ( int i = 0; i < n; i++ )
		{
			float a = (i + .5f) * MathF.Tau / n, b = (i + 1.5f) * MathF.Tau / n;
			if ( way < 0 ) (a, b) = (b, a);
			f.Quad( P( a, radius, 0 ), P( b, radius, 0 ), P( b, radius, thick ), P( a, radius, thick ), rim, -6 );
			f.Quad( P( a, radius, thick ), P( b, radius, thick ), P( b, radius * .78f, thick ), P( a, radius * .78f, thick ), rim, 8 );
			f.Face( P( 0, 0, thick ), P( a, radius * .78f, thick ), P( b, radius * .78f, thick ), glass );
		}
	}

	public static Facets Body()
	{
		var f = new Facets();
		// Frame and low tub. The sides stay inside the tyres.
		Soft( f, new( 0, 0, 13 ), new( 74, 22, 8 ), 2, Kit.Frame );
		Soft( f, new( 0, 0, 17.7f ), new( 72, 32, 5 ), 1.2f, Kit.Marine );
		foreach ( int x in new[] { -23, 23 } ) f.Box( new Vector3( x, 0, 9.2f ), new Vector3( 1.7f, 13, 1.7f ), Kit.Frame );
		foreach ( int s in new[] { -1, 1 } )
		{
			// Arches over all four wheels, and a step between them.
			foreach ( int x in new[] { -23, 23 } ) Soft( f, new( x, 16.7f * s, 20.2f ), new( 25, 10, 2 ), .7f, Kit.Marine, Kit.Marine );
			Soft( f, new( 0, 17 * s, 14.5f ), new( 18, 5.4f, 2.6f ), .6f, Kit.Steel );
		}

		// Open bed. 30 by 30 clear inside.
		f.Box( new Vector3( -20, 0, 20.4f ), new Vector3( 15, 15.2f, .5f ), Kit.Frame, Kit.Gap );
		foreach ( int s in new[] { -1, 1 } )
		{
			Soft( f, new( -20, 16.2f * s, 27 ), new( 34, 2.3f, 14 ), .5f, Kit.Marine );
			Soft( f, new( -20, 16.2f * s, 34.8f ), new( 34, 3, 2.2f ), .6f, Kit.Amber );
			// Three slanted flashes on each side of the bed.
			for ( int i = 0; i < 3; i++ )
			{
				float x = -25 + i * 4.6f, y = 17.42f * s;
				var a = new Vector3( x, y, 24.5f );
				var b = new Vector3( x + 2.9f, y, 24.5f );
				var c = new Vector3( x + 4.7f, y, 30.5f );
				var d = new Vector3( x + 1.8f, y, 30.5f );
				var tint = i == 2 ? Kit.Amber : Kit.Ivory;
				if ( s < 0 ) f.Quad( a, b, c, d, tint );
				else f.Quad( b, a, d, c, tint );
			}
		}
		foreach ( int x in new[] { -36, -4 } )
		{
			Soft( f, new( x, 0, 27 ), new( 2.2f, 30.4f, 14 ), .5f, Kit.Marine );
			Soft( f, new( x, 0, 35.05f ), new( 2.9f, 35.4f, 2.4f ), .6f, Kit.Steel );
		}

		// Roll bar with dark corners.
		foreach ( int s in new[] { -1, 1 } )
		{
			Soft( f, new( 1.5f, 15 * s, 31.6f ), new( 3.6f, 3.8f, 24 ), .6f, Kit.Amber );
			Soft( f, new( 1.5f, 15 * s, 44.9f ), new( 4.4f, 5, 4.2f ), .8f, Kit.Frame );
		}
		Soft( f, new( 1.5f, 0, 45.2f ), new( 3.4f, 25.4f, 3 ), .6f, Kit.Frame );
		Soft( f, new( 1.5f, 0, 38 ), new( 1.6f, 26.4f, 1.6f ), .3f, Kit.Steel );

		// Seat, dash and wheel.
		Soft( f, new( 10.5f, 0, 21.9f ), new( 13, 17, 4 ), 1, Seat );
		Soft( f, new( 5, 0, 30.5f ), new( 3.6f, 16, 16 ), 1, Seat, null, Rotation.FromPitch( -9 ) );
		Soft( f, new( 20.6f, 0, 26.5f ), new( 3, 30, 9 ), .8f, Kit.Frame );
		Helm( f, new( 16.6f, 0, 31.4f ), 5.6f );
		f.Box( new Transform( new Vector3( 18.4f, 0, 29.8f ), Rotation.FromPitch( 28 ) ), new Vector3( 2.4f, .8f, .8f ), Kit.Steel );

		// Hood with a dark intake, grille and lamps.
		Soft( f, new( 29.2f, 0, 25.4f ), new( 15.6f, 32, 11.4f ), 2, Kit.Marine );
		Soft( f, new( 28, 0, 31.4f ), new( 9.6f, 19, 1.8f ), .7f, Kit.Frame );
		foreach ( float y in new[] { -6f, 0, 6 } ) f.Box( new Vector3( 28, y, 32.4f ), new Vector3( 3.4f, 1.1f, .3f ), Kit.Steel );
		Soft( f, new( 36.3f, 0, 25.3f ), new( 1.5f, 13.5f, 7.6f ), .4f, Kit.Frame );
		foreach ( float z in new[] { 23.2f, 25.3f, 27.4f } ) f.Box( new Vector3( 37.1f, 0, z ), new Vector3( .35f, 5.8f, .5f ), Kit.Steel );
		foreach ( int y in new[] { -12, 12 } ) Lamp( f, 36.6f, y, 25.6f, 3.5f, 1.1f, 1, Kit.Frame, Light );
		Soft( f, new( 36.4f, 0, 16.6f ), new( 3.2f, 34, 3.6f ), .9f, Kit.Steel );
		// Tail lamps and rear rail.
		foreach ( int y in new[] { -12, 12 } ) f.Box( new Vector3( -37.2f, y, 24 ), new Vector3( .3f, 2.2f, 1.2f ), Tail );
		Soft( f, new( -36.6f, 0, 16.6f ), new( 2.8f, 30, 3 ), .8f, Kit.Frame );
		return f;
	}

	/// <summary>The steering wheel: a flat ring that leans towards the driver.</summary>
	static void Helm( Facets f, Vector3 centre, float radius )
	{
		var pose = new Transform( centre, Rotation.FromPitch( -62 ) );
		const int n = 10;
		Vector3 P( int i, float r, float z ) => pose.PointToWorld( new Vector3( r * MathF.Cos( i * MathF.Tau / n ), r * MathF.Sin( i * MathF.Tau / n ), z ) );
		for ( int i = 0; i < n; i++ )
		{
			float a = radius, b = radius - 1.5f, h = .7f;
			f.Quad( P( i, a, -h ), P( i + 1, a, -h ), P( i + 1, a, h ), P( i, a, h ), Kit.Rubber );
			f.Quad( P( i + 1, b, -h ), P( i, b, -h ), P( i, b, h ), P( i + 1, b, h ), Kit.Rubber );
			f.Quad( P( i, a, h ), P( i + 1, a, h ), P( i + 1, b, h ), P( i, b, h ), Kit.Rubber, 14 );
			f.Quad( P( i + 1, a, -h ), P( i, a, -h ), P( i, b, -h ), P( i + 1, b, -h ), Kit.Rubber, -8 );
		}
		f.Box( pose, new Vector3( .6f, radius - 1, .45f ), Kit.Steel );
	}

	/// <summary>One chunky tyre lying along Y around its own centre. The same mesh serves both sides.</summary>
	public static Facets Wheel()
	{
		var f = new Facets();
		const int n = 12;
		Vector3 P( float i, float r, float y ) => new( r * MathF.Cos( i * MathF.Tau / n ), y, r * MathF.Sin( i * MathF.Tau / n ) );
		float tread = WheelHalf - 1.2f, wall = WheelRadius - 1.2f;
		for ( int i = 0; i < n; i++ )
		{
			// Every other block of the tread is a shade lighter, so the spin is visible.
			f.Quad( P( i, WheelRadius, tread ), P( i + 1, WheelRadius, tread ), P( i + 1, WheelRadius, -tread ), P( i, WheelRadius, -tread ), Kit.Rubber, i % 2 == 0 ? 12 : -4 );
			foreach ( int s in new[] { -1, 1 } )
			{
				void Ring( float r0, float y0, float r1, float y1, Color32 tint, int shade )
				{
					var (a, b) = s > 0 ? (i + 1, i) : (i, i + 1);
					f.Quad( P( a, r0, y0 * s ), P( b, r0, y0 * s ), P( b, r1, y1 * s ), P( a, r1, y1 * s ), tint, shade );
				}
				Ring( WheelRadius, tread, wall, WheelHalf, Kit.Rubber, 4 );
				Ring( wall, WheelHalf, 5.6f, WheelHalf, Kit.Rubber, 0 );
				Ring( 5.6f, WheelHalf, 5.2f, WheelHalf - .9f, Kit.Amber, -10 );
				Ring( 5.2f, WheelHalf - .9f, 2.4f, WheelHalf - .9f, Kit.Amber, i % 3 == 0 ? -34 : 0 );
				Ring( 2.4f, WheelHalf - .9f, 2, WheelHalf, Kit.Frame, 6 );
				var mid = new Vector3( 0, WheelHalf * s, 0 );
				var p = P( i, 2, WheelHalf * s );
				var q = P( i + 1, 2, WheelHalf * s );
				if ( s > 0 ) f.Face( mid, q, p, Kit.Frame, 10 );
				else f.Face( mid, p, q, Kit.Frame, 10 );
			}
		}
		return f;
	}

	/// <summary>Body and wheels in one mesh, for icons and previews.</summary>
	public static Facets Whole()
	{
		var f = Body();
		var wheel = Wheel().Vertices;
		for ( int i = 0; i < 4; i++ )
		{
			var at = Axle( i );
			foreach ( var v in wheel ) f.Vertices.Add( v with { Position = v.Position + at } );
		}
		return f;
	}

	/// <summary>Wheel centre at rest: front left, front right, back left, back right.</summary>
	public static Vector3 Axle( int wheel ) => new( wheel < 2 ? AxleX : -AxleX, wheel % 2 == 0 ? AxleY : -AxleY, WheelRadius );

	static Model body, rubber;
	public static Model BodyModel => body is { IsError: false } ? body : body = Model.Builder.AddMesh( Body().Mesh() ).Create();
	public static Model WheelModel => rubber is { IsError: false } ? rubber : rubber = Model.Builder.AddMesh( Wheel().Mesh() ).Create();
}
