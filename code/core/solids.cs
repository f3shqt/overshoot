namespace Overshoot;

/// <summary>Convex overlap and containment for placement. No scene access.</summary>
public static class Solids
{
	public static Vector3[] World( Vector3[] hull, Transform pose )
	{
		var result = new Vector3[hull.Length];
		for ( int i = 0; i < hull.Length; i++ ) result[i] = pose.Position + pose.Rotation * hull[i];
		return result;
	}

	public static BBox Bounds( Piece piece )
	{
		var size = piece.Info.Size;
		var box = new BBox( new Vector3( -size.x / 2, -size.y / 2, 0 ), new Vector3( size.x / 2, size.y / 2, size.z ) );
		var low = new Vector3( float.MaxValue );
		var high = new Vector3( float.MinValue );
		foreach ( var corner in box.Corners )
		{
			var p = piece.Position + piece.Rotation * corner;
			low = Vector3.Min( low, p );
			high = Vector3.Max( high, p );
		}
		return new BBox( low, high );
	}

	/// <summary>Unique face normals and edges of a convex point set, by brute force. Hulls have at most eight points.</summary>
	static (List<Vector3> Normals, List<Vector3> Edges) Axes( Vector3[] p )
	{
		var normals = new List<Vector3>();
		var edges = new List<Vector3>();
		void Add( List<Vector3> list, Vector3 v )
		{
			if ( v.LengthSquared < 1e-6f ) return;
			v = v.Normal;
			foreach ( var old in list )
				if ( MathF.Abs( Vector3.Dot( old, v ) ) > .99995f ) return;
			list.Add( v );
		}
		for ( int i = 0; i < p.Length; i++ )
			for ( int j = i + 1; j < p.Length; j++ )
				for ( int k = j + 1; k < p.Length; k++ )
				{
					var n = Vector3.Cross( p[j] - p[i], p[k] - p[i] );
					if ( n.LengthSquared < 1e-4f ) continue;
					n = n.Normal;
					float d = Vector3.Dot( n, p[i] );
					bool above = false, below = false;
					foreach ( var q in p )
					{
						float s = Vector3.Dot( n, q ) - d;
						above |= s > .02f;
						below |= s < -.02f;
					}
					if ( above && below ) continue;
					Add( normals, n );
					Add( edges, p[j] - p[i] );
					Add( edges, p[k] - p[i] );
					Add( edges, p[k] - p[j] );
				}
		return (normals, edges);
	}

	/// <summary>True when two convex hulls share more than <paramref name="skin"/> of depth. Touching faces do not count.</summary>
	public static bool Overlap( Vector3[] a, Vector3[] b, float skin = .6f )
	{
		bool Apart( Vector3 axis )
		{
			float a0 = float.MaxValue, a1 = float.MinValue, b0 = a0, b1 = a1;
			foreach ( var p in a ) { float d = Vector3.Dot( p, axis ); a0 = MathF.Min( a0, d ); a1 = MathF.Max( a1, d ); }
			foreach ( var p in b ) { float d = Vector3.Dot( p, axis ); b0 = MathF.Min( b0, d ); b1 = MathF.Max( b1, d ); }
			return MathF.Min( a1, b1 ) - MathF.Max( a0, b0 ) <= skin;
		}
		var first = Axes( a );
		foreach ( var n in first.Normals ) if ( Apart( n ) ) return false;
		var second = Axes( b );
		foreach ( var n in second.Normals ) if ( Apart( n ) ) return false;
		foreach ( var u in first.Edges )
			foreach ( var v in second.Edges )
			{
				var n = Vector3.Cross( u, v );
				if ( n.LengthSquared > 1e-3f && Apart( n.Normal ) ) return false;
			}
		return true;
	}

	public static bool Overlap( Piece a, Piece b, float skin = .6f )
	{
		if ( !Touch( Bounds( a ), Bounds( b ), -skin ) ) return false;
		var others = b.Info.Hulls.Select( hull => World( hull, b.Pose ) ).Select( hull => (Points: hull, Box: BBox.FromPoints( hull )) ).ToArray();
		foreach ( var hull in a.Info.Hulls )
		{
			var points = World( hull, a.Pose );
			var box = BBox.FromPoints( points );
			foreach ( var other in others )
				if ( Touch( box, other.Box, -skin ) && Overlap( points, other.Points, skin ) ) return true;
		}
		return false;
	}

	public static bool Overlap( Piece a, BBox box, float skin = .6f )
	{
		if ( !Touch( Bounds( a ), box, -skin ) ) return false;
		var corners = box.Corners.ToArray();
		foreach ( var hull in a.Info.Hulls )
			if ( Overlap( World( hull, a.Pose ), corners, skin ) ) return true;
		return false;
	}

	/// <summary>Whether the way from one point to another goes through a box.</summary>
	public static bool Crosses( BBox box, Vector3 from, Vector3 to )
	{
		float start = 0, end = 1;
		for ( int i = 0; i < 3; i++ )
		{
			float p = from[i], d = to[i] - p;
			if ( MathF.Abs( d ) < 1e-5f )
			{
				if ( p < box.Mins[i] || p > box.Maxs[i] ) return false;
				continue;
			}
			float t0 = (box.Mins[i] - p) / d, t1 = (box.Maxs[i] - p) / d;
			if ( t0 > t1 ) (t0, t1) = (t1, t0);
			start = MathF.Max( start, t0 );
			end = MathF.Min( end, t1 );
			if ( start > end ) return false;
		}
		return true;
	}

	public static bool Touch( BBox a, BBox b, float grow = 0 ) =>
		a.Mins.x <= b.Maxs.x + grow && b.Mins.x <= a.Maxs.x + grow &&
		a.Mins.y <= b.Maxs.y + grow && b.Mins.y <= a.Maxs.y + grow &&
		a.Mins.z <= b.Maxs.z + grow && b.Mins.z <= a.Maxs.z + grow;
}
