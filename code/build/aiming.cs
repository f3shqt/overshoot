namespace Overshoot;

/// <summary>One flat face of a part's hull, in the part's local space.</summary>
public sealed class Face
{
	public Vector3 Normal { get; init; }
	public float Offset { get; init; }
	public Vector3[] Points { get; init; }
	public Vector3 Middle => Points.Aggregate( ( a, b ) => a + b ) / Points.Length;

	/// <summary>Extent of the face along one of its own axes.</summary>
	public (float Low, float High) Span( Vector3 axis )
	{
		float low = float.MaxValue, high = float.MinValue;
		foreach ( var p in Points )
		{
			float d = Vector3.Dot( p, axis );
			low = MathF.Min( low, d );
			high = MathF.Max( high, d );
		}
		return (low, high);
	}

	/// <summary>The closest place on this face, straight up or down on a slope, for a part that reaches some way along
	/// each axis.</summary>
	public Vector3 Nearest( Vector3 point, Func<Vector3, float> reach = null )
	{
		float gap = Vector3.Dot( Normal, point ) - Offset;
		point -= Normal.z > .1f ? Vector3.Up * (gap / Normal.z) : Normal * gap;
		var across = MathF.Abs( Normal.z ) > .985f ? Vector3.Left : Vector3.Cross( Vector3.Up, Normal ).Normal;
		foreach ( var axis in new[] { across, Vector3.Cross( Normal, across ).Normal } )
		{
			var (low, high) = Span( axis );
			float half = (high - low) / 2, middle = low + half, margin = reach?.Invoke( axis ) ?? 0;
			float off = Vector3.Dot( point, axis ) - middle;
			// Too long for the face: it may hang over, but not by its middle.
			float room = margin <= half + .1f ? MathF.Max( 0, half - margin ) : MathF.Abs( off ) < half - 1 ? half : 0;
			point += axis * (Math.Clamp( off, -room, room ) - off);
		}
		return point;
	}
}

/// <summary>What the crosshair rests on. Piece is 0 on the ground. Face is null on the ground.</summary>
public readonly record struct Aim( bool Hit, Vector3 Point, Vector3 Normal, int Piece, Face Face, float Distance, Vector3 Eye )
{
	/// <summary>The point is on the overhead working plane, not on the ground.</summary>
	public bool Air { get; init; }

	public static Aim InAir( Vector3 point, Vector3 eye ) => new( true, point, Vector3.Up, 0, null, (point - eye).Length, eye ) { Air = true };
	public static Aim OnGround( Vector3 point, Vector3 normal, Vector3 eye = default ) => new( true, point, normal, 0, null, 0, eye );
}

/// <summary>Exact rays against the records and the height field. Normals are the true faces, never a
/// smoothed or rounded collider, and nothing here touches the scene.</summary>
public static class Aiming
{
	const float Lowest = Ground.MinHeight - 900;
	static readonly Dictionary<PieceInfo, Face[][]> shapes = new();

	public static Face[][] Shape( PieceInfo info )
	{
		if ( shapes.TryGetValue( info, out var found ) ) return found;
		return shapes[info] = info.Hulls.Select( Faces ).ToArray();
	}

	static Face[] Faces( Vector3[] p )
	{
		var faces = new List<Face>();
		for ( int i = 0; i < p.Length; i++ )
			for ( int j = i + 1; j < p.Length; j++ )
				for ( int k = j + 1; k < p.Length; k++ )
				{
					var n = Vector3.Cross( p[j] - p[i], p[k] - p[i] );
					if ( n.LengthSquared < 1e-4f ) continue;
					n = n.Normal;
					float d = Vector3.Dot( n, p[i] );
					bool above = p.Any( q => Vector3.Dot( n, q ) - d > .02f ), below = p.Any( q => Vector3.Dot( n, q ) - d < -.02f );
					if ( above && below ) continue;
					if ( above ) { n = -n; d = -d; }
					// The two halves of a twisted side can be a fraction of a degree apart, and both count.
					var corners = new[] { p[i], p[j], p[k] };
					if ( faces.Any( f => corners.All( f.Points.Contains ) ) ) continue;
					faces.Add( new Face { Normal = n, Offset = d, Points = p.Where( q => MathF.Abs( Vector3.Dot( n, q ) - d ) < .03f ).ToArray() } );
				}
		return faces.ToArray();
	}

	/// <summary>A point on this face of the hull is clear of the edges.</summary>
	public static bool WellOn( Face[] hull, Face face, Vector3 point ) =>
		hull.All( f => f == face || Vector3.Dot( f.Normal, point ) - f.Offset < -1 );

	/// <summary>The nearest hull entered from outside. A ray that starts inside a hull passes through it.</summary>
	static bool Enter( Piece piece, Vector3 from, Vector3 look, ref float nearest, out Face face )
	{
		face = null;
		var turn = piece.Rotation.Inverse;
		var a = turn * (from - piece.Position);
		var d = turn * look;
		foreach ( var hull in Shape( piece.Info ) )
		{
			float start = float.MinValue, end = float.MaxValue;
			Face first = null;
			foreach ( var f in hull )
			{
				float gap = Vector3.Dot( f.Normal, a ) - f.Offset, speed = Vector3.Dot( f.Normal, d );
				if ( MathF.Abs( speed ) < 1e-6f )
				{
					if ( gap <= 0 ) continue;
					start = float.MaxValue;
					break;
				}
				float t = -gap / speed;
				if ( speed > 0 ) end = MathF.Min( end, t );
				else if ( t > start ) { start = t; first = f; }
			}
			if ( start > end || start < 0 || start >= nearest || first == null ) continue;
			nearest = start;
			face = first;
		}
		return face != null;
	}

	public static Aim Cast( Course course, Vector3 from, Vector3 look, float reach, Func<Piece, bool> filter = null )
	{
		look = look.Normal;
		// From high above, most of the ray is empty sky. Stop just under the deepest ground.
		if ( look.z < -.01f ) reach = MathF.Min( reach, MathF.Max( 0, (from.z - Lowest) / -look.z ) );
		float nearest = reach;
		Piece hit = default;
		Face face = null;
		const float Leg = 400;
		for ( float t = 0; t < reach && t < nearest; t += Leg )
		{
			var a = from + look * t;
			var b = from + look * MathF.Min( reach, t + Leg );
			foreach ( var piece in course.Near( new BBox( Vector3.Min( a, b ) - 1, Vector3.Max( a, b ) + 1 ) ) )
				if ( (filter == null || filter( piece )) && Enter( piece, from, look, ref nearest, out var f ) )
				{
					hit = piece;
					face = f;
				}
		}
		bool ground = Land( course.Ground, from, look, ref nearest );
		if ( !ground && face == null ) return default;
		var point = from + look * nearest;
		if ( !ground ) return new Aim( true, point, hit.Rotation * face.Normal, hit.Id, face, nearest, from );
		point.z = course.Ground.Sample( point.x, point.y, out var normal );
		return new Aim( true, point, normal, 0, null, nearest, from );
	}

	/// <summary>The working plane, unless a part is in front of it. Falls back to the ground when the plane is out of sight.</summary>
	public static Aim OnPlane( Course course, Vector3 from, Vector3 look, float reach, float height, Func<Piece, bool> filter = null )
	{
		look = look.Normal;
		var aim = Cast( course, from, look, reach, filter );
		float t = MathF.Abs( look.z ) < .001f ? -1 : (height - from.z) / look.z;
		if ( t <= 0 || t > reach || aim.Piece != 0 && aim.Distance <= t ) return aim;
		return Aim.InAir( (from + look * t).WithZ( height ), from );
	}

	/// <summary>First downward crossing of solid ground. Undersides of islands do not count.</summary>
	static bool Land( Ground ground, Vector3 from, Vector3 look, ref float nearest )
	{
		const float Stride = 20;
		float Gap( float t ) { var p = from + look * t; return p.z - ground.HeightAt( p ); }
		float before = look.z < -.01f ? Math.Clamp( (from.z - Ground.MaxHeight - 1) / -look.z, 0, nearest ) : 0;
		float last = Gap( before );
		for ( float t = MathF.Min( before + Stride, nearest ); ; t = MathF.Min( t + Stride, nearest ) )
		{
			float now = Gap( t );
			if ( last >= 0 && now < 0 )
			{
				float a = before, b = t;
				for ( int i = 0; i < 14; i++ )
				{
					float m = (a + b) / 2;
					if ( Gap( m ) >= 0 ) a = m;
					else b = m;
				}
				if ( ground.Solid( from + look * b ) ) { nearest = a; return true; }
			}
			if ( t >= nearest ) return false;
			last = now;
			before = t;
		}
	}

	public static bool Inside( Course course, Vector3 point, Func<Piece, bool> filter = null )
	{
		foreach ( var piece in course.Near( point, .5f ) )
		{
			if ( filter != null && !filter( piece ) ) continue;
			var p = piece.Rotation.Inverse * (point - piece.Position);
			if ( Shape( piece.Info ).Any( hull => hull.All( f => Vector3.Dot( f.Normal, p ) < f.Offset - .1f ) ) ) return true;
		}
		return false;
	}
}
