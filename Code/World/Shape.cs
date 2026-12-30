namespace Overshoot;

/// <summary>Deterministic maths for the world presets. Every machine has to build the same ground from the same code.</summary>
internal static class Shape
{
	public static float Ease( float low, float high, float value )
	{
		float t = Math.Clamp( (value - low) / (high - low), 0, 1 );
		return t * t * (3 - 2 * t);
	}

	public static float Mix( float a, float b, float t ) => a + (b - a) * t;
	public static float Length( float x, float y ) => MathF.Sqrt( x * x + y * y );

	public static uint Hash( int x, int y, int seed )
	{
		unchecked
		{
			uint h = (uint)x * 374761393u + (uint)y * 668265263u + (uint)seed * 2246822519u;
			h = (h ^ (h >> 13)) * 1274126177u;
			return h ^ (h >> 16);
		}
	}

	/// <summary>0..1 for a lattice point.</summary>
	public static float Roll( int x, int y, int seed ) => (Hash( x, y, seed ) & 0xFFFF) / 65535f;

	/// <summary>Smooth value noise, -1..1.</summary>
	public static float Noise( float x, float y, int seed )
	{
		int i = (int)MathF.Floor( x ), j = (int)MathF.Floor( y );
		float u = x - i, v = y - j;
		u = u * u * (3 - 2 * u);
		v = v * v * (3 - 2 * v);
		float a = Mix( Roll( i, j, seed ), Roll( i + 1, j, seed ), u );
		float b = Mix( Roll( i, j + 1, seed ), Roll( i + 1, j + 1, seed ), u );
		return Mix( a, b, v ) * 2 - 1;
	}

	/// <summary>Signed distance to a rounded rectangle, negative inside.</summary>
	public static float Box( float x, float y, float halfX, float halfY, float round )
	{
		float a = MathF.Abs( x ) - halfX + round, b = MathF.Abs( y ) - halfY + round;
		return Length( MathF.Max( a, 0 ), MathF.Max( b, 0 ) ) + MathF.Min( MathF.Max( a, b ), 0 ) - round;
	}

	/// <summary>A round hill, 1 at the centre and 0 from the radius out.</summary>
	public static float Hill( float x, float y, float radiusX, float radiusY )
	{
		float r = MathF.Max( 0, 1 - x * x / (radiusX * radiusX) - y * y / (radiusY * radiusY) );
		return r * r;
	}

	/// <summary>Beach and sea bed. Distance is from the waterline, negative inland. Ends well under every KillZ.</summary>
	public static float Shore( float distance, float inland, float water, float beach )
	{
		if ( distance < 0 ) return Mix( inland, water, Ease( -beach, 0, distance ) * .55f + Math.Clamp( distance / beach + 1, 0, 1 ) * .45f );
		return distance < 350 ? water - distance * .2f : water - 70 - (distance - 350) * .55f;
	}
}

/// <summary>Small seeded generator. System.Random is not guaranteed to repeat between versions.</summary>
internal struct Dice
{
	uint state;
	public Dice( int seed ) => state = Shape.Hash( seed, 77, 9176 ) | 1;
	public float Unit()
	{
		state ^= state << 13;
		state ^= state >> 17;
		state ^= state << 5;
		return (state & 0xFFFFFF) / 16777216f;
	}
	public float Range( float low, float high ) => low + (high - low) * Unit();
	public int Pick( int count ) => (int)(Unit() * count);
}

/// <summary>A smooth road or channel centre line through control points. Z is the height of its surface.</summary>
internal sealed class Trail
{
	const int Group = 8;
	readonly Vector3[] points;
	readonly float[] along;
	readonly (float X0, float Y0, float X1, float Y1)[] boxes;
	public float Length => along[^1];
	public IReadOnlyList<Vector3> Points => points;

	/// <summary>Soften spreads each corner out, so a bend has one wide radius that a fast runner can hold.</summary>
	public Trail( bool closed, int soften, params Vector3[] knots )
	{
		int n = knots.Length, spans = closed ? n : n - 1;
		Vector3 Knot( int i ) => closed ? knots[((i % n) + n) % n] : i < 0 ? knots[0] * 2 - knots[1] : i >= n ? knots[n - 1] * 2 - knots[n - 2] : knots[i];
		var list = new List<Vector3> { knots[0] };
		for ( int s = 0; s < spans; s++ )
		{
			Vector3 a = Knot( s - 1 ), b = Knot( s ), c = Knot( s + 1 ), d = Knot( s + 2 );
			int steps = Math.Max( 4, (int)MathF.Ceiling( (c - b).Length / 110 ) );
			for ( int i = 1; i <= steps; i++ )
			{
				float t = i / (float)steps, t2 = t * t, t3 = t2 * t;
				var p = (b * 2 + (c - a) * t + (a * 2 - b * 5 + c * 4 - d) * t2 + (b * 3 - a - c * 3 + d) * t3) * .5f;
				// Height eases straight between knots, so a road never dips before it climbs.
				list.Add( p.WithZ( Shape.Mix( b.z, c.z, t * .7f + Shape.Ease( 0, 1, t ) * .3f ) ) );
			}
		}
		points = list.ToArray();
		int last = points.Length - 1;
		for ( int pass = 0; pass < soften; pass++ )
		{
			var old = points.ToArray();
			for ( int i = closed ? 0 : 1; i < last; i++ )
				points[i] = old[i] * .5f + (old[i == 0 ? last - 1 : i - 1] + old[i + 1]) * .25f;
			if ( closed ) points[last] = points[0];
		}
		along = new float[points.Length];
		for ( int i = 1; i < points.Length; i++ ) along[i] = along[i - 1] + (points[i] - points[i - 1]).WithZ( 0 ).Length;
		boxes = new (float, float, float, float)[(points.Length - 1 + Group - 1) / Group];
		for ( int g = 0; g < boxes.Length; g++ )
		{
			var (x0, y0, x1, y1) = (float.MaxValue, float.MaxValue, float.MinValue, float.MinValue);
			for ( int i = g * Group; i <= Math.Min( points.Length - 1, (g + 1) * Group ); i++ )
			{
				x0 = MathF.Min( x0, points[i].x ); x1 = MathF.Max( x1, points[i].x );
				y0 = MathF.Min( y0, points[i].y ); y1 = MathF.Max( y1, points[i].y );
			}
			boxes[g] = (x0, y0, x1, y1);
		}
	}

	/// <summary>Distance from the centre line, the surface height there and the distance along the line.</summary>
	public (float Distance, float Z, float Along) Nearest( float x, float y )
	{
		float best = float.MaxValue, z = 0, at = 0;
		for ( int g = 0; g < boxes.Length; g++ )
		{
			var b = boxes[g];
			float ox = MathF.Max( MathF.Max( b.X0 - x, x - b.X1 ), 0 ), oy = MathF.Max( MathF.Max( b.Y0 - y, y - b.Y1 ), 0 );
			if ( ox * ox + oy * oy >= best ) continue;
			for ( int i = g * Group; i < Math.Min( points.Length - 1, (g + 1) * Group ); i++ )
			{
				float ax = points[i].x, ay = points[i].y, dx = points[i + 1].x - ax, dy = points[i + 1].y - ay;
				float t = Math.Clamp( ((x - ax) * dx + (y - ay) * dy) / MathF.Max( dx * dx + dy * dy, 1e-4f ), 0, 1 );
				float ex = ax + dx * t - x, ey = ay + dy * t - y, d = ex * ex + ey * ey;
				if ( d >= best ) continue;
				best = d;
				z = Shape.Mix( points[i].z, points[i + 1].z, t );
				at = Shape.Mix( along[i], along[i + 1], t );
			}
		}
		return (MathF.Sqrt( best ), z, at);
	}

	public (Vector3 Point, float Yaw) At( float distance )
	{
		distance = Math.Clamp( distance, 0, Length );
		int i = 0;
		while ( i < points.Length - 2 && along[i + 1] < distance ) i++;
		var step = points[i + 1] - points[i];
		float t = (distance - along[i]) / MathF.Max( along[i + 1] - along[i], 1e-4f );
		return (points[i] + step * t, MathF.Atan2( step.y, step.x ) * 180 / MathF.PI);
	}

	/// <summary>Cut or fill the ground so the line has a level cross-section and wide shoulders.</summary>
	public float Grade( float ground, float x, float y, float half, float shoulder )
	{
		var (distance, z, _) = Nearest( x, y );
		return distance > half + shoulder ? ground : Shape.Mix( z, ground, Shape.Ease( half, half + shoulder, distance ) );
	}
}
