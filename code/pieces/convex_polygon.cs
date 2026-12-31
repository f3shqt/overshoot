namespace Overshoot;

public readonly record struct Extent( float Left, float Bottom, float Right, float Top )
{
	public float Width => Right - Left;
	public float Height => Top - Bottom;
}

public readonly record struct HalfPlane( Vector2 Normal, float Distance )
{
	public static HalfPlane LeftOf( float x ) => new( new( 1, 0 ), x );
	public static HalfPlane RightOf( float x ) => new( new( -1, 0 ), -x );
	public static HalfPlane Below( float y ) => new( new( 0, 1 ), y );
	public static HalfPlane Above( float y ) => new( new( 0, -1 ), -y );

	public static HalfPlane InsideEdge( Vector2 from, Vector2 to, float inset = 0 )
	{
		var outward = ConvexPolygon.OutwardNormal( from, to );
		return new( outward, Vector2.Dot( outward, from ) - inset );
	}

	public float SignedDistanceTo( Vector2 point ) => Vector2.Dot( Normal, point ) - Distance;
}

public static class ConvexPolygon
{
	const float OnLineTolerance = .02f, MinAverageThickness = .08f;
	const float CutGridPerInch = 256;
	const float HalfRightAngleSine = .707f, MinCornerSine = .2f, MaxCutShareOfEdge = .38f;
	const float FoldedBackTurn = .02f, MinShrunkEdgeProgress = .05f;

	public static Vector2[] StandingRectangle( float halfWidth, float height ) => Rectangle( -halfWidth, 0, halfWidth, height );

	public static Vector2[] CentredRectangle( float halfWidth, float halfHeight ) =>
		Rectangle( -halfWidth, -halfHeight, halfWidth, halfHeight );

	public static Vector2[] Rectangle( float left, float bottom, float right, float top ) =>
		new Vector2[] { new( left, bottom ), new( right, bottom ), new( right, top ), new( left, top ) };

	public static Vector2[] Regular( Vector2 centre, float radius, int sides, float turnedBySides = 0 )
	{
		Vector2 Corner( int i )
		{
			float angle = (i + turnedBySides) * MathF.Tau / sides;
			return centre + new Vector2( MathF.Cos( angle ), MathF.Sin( angle ) ) * radius;
		}
		return Enumerable.Range( 0, sides ).Select( Corner ).ToArray();
	}

	public static Vector2[] Anticlockwise( Vector2[] ring ) => SignedArea( ring ) < 0 ? ring.Reverse().ToArray() : ring.ToArray();

	static float SignedArea( IReadOnlyList<Vector2> ring )
	{
		float doubled = 0;
		for ( int i = 0; i < ring.Count; i++ )
		{
			var a = ring[i];
			var b = ring[(i + 1) % ring.Count];
			doubled += a.x * b.y - a.y * b.x;
		}
		return doubled / 2;
	}

	public static Extent ExtentOf( IReadOnlyCollection<Vector2> ring ) =>
		new( ring.Min( p => p.x ), ring.Min( p => p.y ), ring.Max( p => p.x ), ring.Max( p => p.y ) );

	public static Vector2 OutwardNormal( Vector2 from, Vector2 to )
	{
		var way = (to - from).Normal;
		return new Vector2( way.y, -way.x );
	}

	public static Vector2 InwardNormal( Vector2 from, Vector2 to )
	{
		var way = (to - from).Normal;
		return new Vector2( -way.y, way.x );
	}

	public static IEnumerable<(Vector2 From, Vector2 To)> EdgesOf( Vector2[] ring )
	{
		for ( int i = 0; i < ring.Length; i++ ) yield return (ring[i], ring[(i + 1) % ring.Length]);
	}

	/// <summary>Null when nothing worth drawing is left.</summary>
	public static Vector2[] Within( Vector2[] ring, IEnumerable<HalfPlane> halfPlanes )
	{
		foreach ( var halfPlane in halfPlanes )
		{
			ring = Split( ring, halfPlane ).Inside;
			if ( ring == null ) return null;
		}
		return ring;
	}

	/// <summary>Either part is null when nothing worth drawing is left of it. The other part then takes the offcut, so no crack opens.</summary>
	public static (Vector2[] Inside, Vector2[] Outside) Split( Vector2[] ring, HalfPlane halfPlane )
	{
		var distances = ring.Select( halfPlane.SignedDistanceTo ).ToArray();
		if ( distances.All( IsInside ) ) return (ring, null);
		if ( distances.All( IsOutside ) ) return (null, ring);
		var inside = new List<Vector2>();
		var outside = new List<Vector2>();
		for ( int i = 0; i < ring.Length; i++ )
		{
			int next = (i + 1) % ring.Length;
			if ( IsInside( distances[i] ) ) inside.Add( ring[i] );
			if ( IsOutside( distances[i] ) ) outside.Add( ring[i] );
			if ( !CrossesLine( distances[i], distances[next] ) ) continue;
			var crossing = SnapToGrid( ring[i] + (ring[next] - ring[i]) * (distances[i] / (distances[i] - distances[next])) );
			inside.Add( crossing );
			outside.Add( crossing );
		}
		if ( IsSliver( outside ) ) return (ring, null);
		if ( IsSliver( inside ) ) return (null, ring);
		return (inside.ToArray(), outside.ToArray());
	}

	static bool IsInside( float distance ) => distance <= OnLineTolerance;
	static bool IsOutside( float distance ) => distance >= -OnLineTolerance;
	static bool CrossesLine( float from, float to ) => !IsOutside( from ) && !IsInside( to ) || !IsInside( from ) && !IsOutside( to );

	static Vector2 SnapToGrid( Vector2 point ) =>
		new( MathF.Round( point.x * CutGridPerInch ) / CutGridPerInch, MathF.Round( point.y * CutGridPerInch ) / CutGridPerInch );

	static bool IsSliver( List<Vector2> ring )
	{
		if ( ring.Count < 3 ) return true;
		var extent = ExtentOf( ring );
		return SignedArea( ring ) < MinAverageThickness * MathF.Max( extent.Width, extent.Height );
	}

	public static Vector2[] WithCutCorners( Vector2[] ring, float cut )
	{
		var result = new List<Vector2>();
		for ( int i = 0; i < ring.Length; i++ )
		{
			var corner = ring[i];
			var toPrevious = ring[(i + ring.Length - 1) % ring.Length] - corner;
			var toNext = ring[(i + 1) % ring.Length] - corner;
			float halfAngle = MathF.Acos( Math.Clamp( Vector2.Dot( toPrevious.Normal, toNext.Normal ), -1, 1 ) ) / 2;
			float setBack = MathF.Min(
				cut * HalfRightAngleSine / MathF.Max( MinCornerSine, MathF.Sin( halfAngle ) ),
				MaxCutShareOfEdge * MathF.Min( toPrevious.Length, toNext.Length ) );
			result.Add( corner + toPrevious.Normal * setBack );
			result.Add( corner + toNext.Normal * setBack );
		}
		return result.ToArray();
	}

	/// <summary>Null when an edge would vanish.</summary>
	public static Vector2[] Shrunk( Vector2[] ring, float inset )
	{
		var result = new Vector2[ring.Length];
		for ( int i = 0; i < ring.Length; i++ )
		{
			var before = InwardNormal( ring[(i + ring.Length - 1) % ring.Length], ring[i] );
			var after = InwardNormal( ring[i], ring[(i + 1) % ring.Length] );
			float turn = 1 + Vector2.Dot( before, after );
			if ( turn < FoldedBackTurn ) return null;
			result[i] = ring[i] + (before + after) * (inset / turn);
		}
		for ( int i = 0; i < ring.Length; i++ )
		{
			int next = (i + 1) % ring.Length;
			if ( Vector2.Dot( result[next] - result[i], ring[next] - ring[i] ) <= MinShrunkEdgeProgress ) return null;
		}
		return result;
	}
}
