namespace Overshoot;

public static class Solids
{
	public const float TouchSkin = .6f;
	const float ColumnHalfHeight = 20000;
	const float SamePlaneTolerance = .02f, SameDirectionDot = .99995f;
	const float MinEdgeLengthSquared = 1e-6f, MinFaceCrossSquared = 1e-4f, MinEdgeCrossSquared = 1e-3f;

	public static Vector3[] World( Vector3[] hull, Transform pose )
	{
		var result = new Vector3[hull.Length];
		for ( int i = 0; i < hull.Length; i++ ) result[i] = pose.Position + pose.Rotation * hull[i];
		return result;
	}

	public static BBox Bounds( Piece piece )
	{
		var size = piece.Info.Size;
		var localBox = new BBox( new Vector3( -size.x / 2, -size.y / 2, 0 ), new Vector3( size.x / 2, size.y / 2, size.z ) );
		var low = new Vector3( float.MaxValue );
		var high = new Vector3( float.MinValue );
		foreach ( var localCorner in localBox.Corners )
		{
			var corner = piece.Position + piece.Rotation * localCorner;
			low = Vector3.Min( low, corner );
			high = Vector3.Max( high, corner );
		}
		return new BBox( low, high );
	}

	public static BBox Bounds( IEnumerable<Piece> pieces )
	{
		var low = new Vector3( float.MaxValue );
		var high = new Vector3( float.MinValue );
		foreach ( var bounds in pieces.Select( Bounds ) )
		{
			low = Vector3.Min( low, bounds.Mins );
			high = Vector3.Max( high, bounds.Maxs );
		}
		return new BBox( low, high );
	}

	public static BBox ColumnThrough( BBox footprint ) =>
		new( footprint.Mins.WithZ( -ColumnHalfHeight ), footprint.Maxs.WithZ( ColumnHalfHeight ) );

	public static bool Overlap( Vector3[] a, Vector3[] b, float skin = TouchSkin )
	{
		bool IsSeparating( Vector3 axis )
		{
			var (lowA, highA) = Extent( a, axis );
			var (lowB, highB) = Extent( b, axis );
			return MathF.Min( highA, highB ) - MathF.Max( lowA, lowB ) <= skin;
		}

		var axesA = FindAxes( a );
		if ( axesA.Normals.Any( IsSeparating ) ) return false;
		var axesB = FindAxes( b );
		if ( axesB.Normals.Any( IsSeparating ) ) return false;
		foreach ( var edgeA in axesA.Edges )
			foreach ( var edgeB in axesB.Edges )
			{
				var axis = Vector3.Cross( edgeA, edgeB );
				if ( axis.LengthSquared > MinEdgeCrossSquared && IsSeparating( axis.Normal ) ) return false;
			}
		return true;
	}

	public static bool Overlap( Piece a, Piece b, float skin = TouchSkin )
	{
		if ( !Touch( Bounds( a ), Bounds( b ), -skin ) ) return false;
		foreach ( var hullA in a.Info.Hulls )
		{
			var worldA = World( hullA, a.Pose );
			foreach ( var hullB in b.Info.Hulls )
				if ( Overlap( worldA, World( hullB, b.Pose ), skin ) ) return true;
		}
		return false;
	}

	public static bool Overlap( Piece piece, BBox box, float skin = TouchSkin )
	{
		if ( !Touch( Bounds( piece ), box, -skin ) ) return false;
		var corners = box.Corners.ToArray();
		return piece.Info.Hulls.Any( hull => Overlap( World( hull, piece.Pose ), corners, skin ) );
	}

	public static bool Touch( BBox a, BBox b, float grow = 0 ) =>
		a.Mins.x <= b.Maxs.x + grow && b.Mins.x <= a.Maxs.x + grow &&
		a.Mins.y <= b.Maxs.y + grow && b.Mins.y <= a.Maxs.y + grow &&
		a.Mins.z <= b.Maxs.z + grow && b.Mins.z <= a.Maxs.z + grow;

	static (float Low, float High) Extent( Vector3[] hull, Vector3 axis )
	{
		float low = float.MaxValue, high = float.MinValue;
		foreach ( var point in hull )
		{
			float distance = Vector3.Dot( point, axis );
			low = MathF.Min( low, distance );
			high = MathF.Max( high, distance );
		}
		return (low, high);
	}

	static (List<Vector3> Normals, List<Vector3> Edges) FindAxes( Vector3[] hull )
	{
		var normals = new List<Vector3>();
		var edges = new List<Vector3>();
		for ( int i = 0; i < hull.Length; i++ )
			for ( int j = i + 1; j < hull.Length; j++ )
				for ( int k = j + 1; k < hull.Length; k++ )
				{
					var cross = Vector3.Cross( hull[j] - hull[i], hull[k] - hull[i] );
					if ( cross.LengthSquared < MinFaceCrossSquared ) continue;
					var normal = cross.Normal;
					if ( !IsOnSurface( hull, hull[i], normal ) ) continue;
					AddDirection( normals, normal );
					AddDirection( edges, hull[j] - hull[i] );
					AddDirection( edges, hull[k] - hull[i] );
					AddDirection( edges, hull[k] - hull[j] );
				}
		return (normals, edges);
	}

	static bool IsOnSurface( Vector3[] hull, Vector3 planePoint, Vector3 planeNormal )
	{
		float planeDistance = Vector3.Dot( planeNormal, planePoint );
		bool hasPointAbove = false, hasPointBelow = false;
		foreach ( var point in hull )
		{
			float height = Vector3.Dot( planeNormal, point ) - planeDistance;
			hasPointAbove |= height > SamePlaneTolerance;
			hasPointBelow |= height < -SamePlaneTolerance;
		}
		return !(hasPointAbove && hasPointBelow);
	}

	static void AddDirection( List<Vector3> directions, Vector3 vector )
	{
		if ( vector.LengthSquared < MinEdgeLengthSquared ) return;
		var direction = vector.Normal;
		foreach ( var known in directions )
			if ( MathF.Abs( Vector3.Dot( known, direction ) ) > SameDirectionDot ) return;
		directions.Add( direction );
	}
}
