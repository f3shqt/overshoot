namespace Overshoot;

internal sealed class Trail
{
	const int SegmentsPerArea = 8;
	const int MinStepsPerSpan = 4;
	const float InterpolatedSpacing = 110, WalkSpacing = 150;
	const float MinLength = 1e-4f;

	readonly record struct Area( float MinX, float MinY, float MaxX, float MaxY )
	{
		public static Area Around( IEnumerable<Vector3> points )
		{
			var area = new Area( float.MaxValue, float.MaxValue, float.MinValue, float.MinValue );
			foreach ( var point in points )
				area = new Area( MathF.Min( area.MinX, point.x ), MathF.Min( area.MinY, point.y ), MathF.Max( area.MaxX, point.x ), MathF.Max( area.MaxY, point.y ) );
			return area;
		}

		public float SquaredDistanceTo( float x, float y )
		{
			float outsideX = MathF.Max( MathF.Max( MinX - x, x - MaxX ), 0 ), outsideY = MathF.Max( MathF.Max( MinY - y, y - MaxY ), 0 );
			return outsideX * outsideX + outsideY * outsideY;
		}
	}

	readonly Vector3[] points;
	readonly float[] distances;
	readonly Area[] areas;

	public float Length => distances[^1];

	Trail( Vector3[] points )
	{
		this.points = points;
		distances = new float[points.Length];
		for ( int i = 1; i < points.Length; i++ ) distances[i] = distances[i - 1] + (points[i] - points[i - 1]).WithZ( 0 ).Length;
		areas = new Area[(points.Length - 1 + SegmentsPerArea - 1) / SegmentsPerArea];
		for ( int i = 0; i < areas.Length; i++ ) areas[i] = Area.Around( points.Take( EndOfArea( i ) + 1 ).Skip( i * SegmentsPerArea ) );
	}

	public static Trail Open( int smoothingPasses, params Vector3[] knots )
	{
		Vector3 Knot( int i ) =>
			i < 0 ? knots[0] * 2 - knots[1]
			: i >= knots.Length ? knots[^1] * 2 - knots[^2]
			: knots[i];

		var points = Interpolate( Knot, knots.Length - 1 );
		for ( int pass = 0; pass < smoothingPasses; pass++ )
		{
			var previous = points.ToArray();
			for ( int i = 1; i < points.Length - 1; i++ ) points[i] = Smooth( previous[i - 1], previous[i], previous[i + 1] );
		}
		return new Trail( points );
	}

	public static Trail Loop( int smoothingPasses, params Vector3[] knots )
	{
		var points = Interpolate( i => knots[(i + knots.Length) % knots.Length], knots.Length );
		int last = points.Length - 1;
		for ( int pass = 0; pass < smoothingPasses; pass++ )
		{
			var previous = points.ToArray();
			for ( int i = 0; i < last; i++ ) points[i] = Smooth( previous[i == 0 ? last - 1 : i - 1], previous[i], previous[i + 1] );
			points[last] = points[0];
		}
		return new Trail( points );
	}

	static Vector3 Smooth( Vector3 before, Vector3 point, Vector3 after ) => point * .5f + (before + after) * .25f;

	static Vector3[] Interpolate( Func<int, Vector3> knot, int spans )
	{
		var points = new List<Vector3> { knot( 0 ) };
		for ( int span = 0; span < spans; span++ )
		{
			Vector3 before = knot( span - 1 ), from = knot( span ), to = knot( span + 1 ), after = knot( span + 2 );
			int steps = Math.Max( MinStepsPerSpan, (int)MathF.Ceiling( (to - from).Length / InterpolatedSpacing ) );
			for ( int i = 1; i <= steps; i++ )
			{
				float share = i / (float)steps;
				float height = Easing.Mix( from.z, to.z, share * .7f + Easing.SmoothStep( share ) * .3f );
				points.Add( CatmullRom( before, from, to, after, share ).WithZ( height ) );
			}
		}
		return points.ToArray();
	}

	static Vector3 CatmullRom( Vector3 before, Vector3 from, Vector3 to, Vector3 after, float share )
	{
		float squared = share * share, cubed = squared * share;
		return (from * 2 + (to - before) * share + (before * 2 - from * 5 + to * 4 - after) * squared + (from * 3 - before - to * 3 + after) * cubed) * .5f;
	}

	int EndOfArea( int area ) => Math.Min( points.Length - 1, (area + 1) * SegmentsPerArea );

	public float DistanceTo( float x, float y ) => Nearest( x, y ).Distance;

	public (float Distance, float SurfaceHeight) Nearest( float x, float y )
	{
		float leastSquared = float.MaxValue, height = 0;
		for ( int area = 0; area < areas.Length; area++ )
		{
			if ( areas[area].SquaredDistanceTo( x, y ) >= leastSquared ) continue;
			for ( int i = area * SegmentsPerArea; i < EndOfArea( area ); i++ )
			{
				Vector3 from = points[i], to = points[i + 1];
				float stepX = to.x - from.x, stepY = to.y - from.y;
				float share = Math.Clamp( ((x - from.x) * stepX + (y - from.y) * stepY) / MathF.Max( stepX * stepX + stepY * stepY, MinLength ), 0, 1 );
				float offsetX = from.x + stepX * share - x, offsetY = from.y + stepY * share - y;
				float squared = offsetX * offsetX + offsetY * offsetY;
				if ( squared >= leastSquared ) continue;
				leastSquared = squared;
				height = Easing.Mix( from.z, to.z, share );
			}
		}
		return (MathF.Sqrt( leastSquared ), height);
	}

	public (Vector3 Point, float Yaw) At( float distance )
	{
		distance = Math.Clamp( distance, 0, Length );
		int i = 0;
		while ( i < points.Length - 2 && distances[i + 1] < distance ) i++;
		var step = points[i + 1] - points[i];
		float share = (distance - distances[i]) / MathF.Max( distances[i + 1] - distances[i], MinLength );
		return (points[i] + step * share, MathF.Atan2( step.y, step.x ) * 180 / MathF.PI);
	}

	public Vector3[] PointsBetween( float from, float to )
	{
		var walked = new List<Vector3>();
		for ( float distance = from; distance < to; distance += WalkSpacing ) walked.Add( At( distance ).Point );
		walked.Add( At( to ).Point );
		return walked.ToArray();
	}

	public float LevelGround( float ground, float x, float y, float halfWidth, float shoulderWidth )
	{
		var (distance, height) = Nearest( x, y );
		float outerEdge = halfWidth + shoulderWidth;
		return distance > outerEdge ? ground : Easing.Mix( height, ground, Easing.SmoothStep( halfWidth, outerEdge, distance ) );
	}
}
