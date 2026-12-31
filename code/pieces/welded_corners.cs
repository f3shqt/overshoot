namespace Overshoot;

sealed class WeldedCorners
{
	const float WeldDistance = .02f, CellsPerInch = 16;
	const float MaxSquaredDistanceFromEdge = .0002f;

	readonly Dictionary<(int, int, int), Vector3> cornerByCell = new();
	readonly Vector3[] cornersByX;
	readonly float[] sortedX;

	public WeldedCorners( IEnumerable<Vector3[]> rings )
	{
		foreach ( var ring in rings )
			for ( int i = 0; i < ring.Length; i++ ) ring[i] = Weld( ring[i] );
		cornersByX = cornerByCell.Values.Distinct().OrderBy( corner => corner.x ).ToArray();
		sortedX = cornersByX.Select( corner => corner.x ).ToArray();
	}

	Vector3 Weld( Vector3 corner )
	{
		if ( FindNear( corner ) is Vector3 known ) return known;
		cornerByCell[(Cell( corner.x ), Cell( corner.y ), Cell( corner.z ))] = corner;
		return corner;
	}

	Vector3? FindNear( Vector3 corner )
	{
		for ( int x = Cell( corner.x - WeldDistance ); x <= Cell( corner.x + WeldDistance ); x++ )
			for ( int y = Cell( corner.y - WeldDistance ); y <= Cell( corner.y + WeldDistance ); y++ )
				for ( int z = Cell( corner.z - WeldDistance ); z <= Cell( corner.z + WeldDistance ); z++ )
					if ( cornerByCell.TryGetValue( (x, y, z), out var known ) && (known - corner).LengthSquared < WeldDistance * WeldDistance )
						return known;
		return null;
	}

	static int Cell( float inches ) => (int)MathF.Floor( inches * CellsPerInch );

	public IEnumerable<Vector3> Between( Vector3 from, Vector3 to )
	{
		float length = (to - from).Length;
		var way = (to - from) / length;
		float left = MathF.Min( from.x, to.x ) - WeldDistance, right = MathF.Max( from.x, to.x ) + WeldDistance;
		var found = new List<(float Along, Vector3 Corner)>();
		for ( int i = FirstIndexFrom( left ); i < sortedX.Length && sortedX[i] <= right; i++ )
		{
			var offset = cornersByX[i] - from;
			float along = Vector3.Dot( offset, way );
			bool isBetweenEnds = along > WeldDistance && along < length - WeldDistance;
			if ( isBetweenEnds && (offset - way * along).LengthSquared < MaxSquaredDistanceFromEdge ) found.Add( (along, cornersByX[i]) );
		}
		return found.OrderBy( corner => corner.Along ).Select( corner => corner.Corner );
	}

	int FirstIndexFrom( float x )
	{
		int found = Array.BinarySearch( sortedX, x );
		return found < 0 ? ~found : found;
	}
}
