namespace Overshoot;

/// <summary>Boxes by ID, found through the squares of the map they cover.</summary>
public sealed class BoxIndex
{
	const float Square = 400;
	readonly Dictionary<int, BBox> boxes = new();
	readonly Dictionary<(int, int), List<int>> squares = new();

	public BBox this[int id] => boxes[id];

	static IEnumerable<(int, int)> SquaresUnder( BBox box )
	{
		for ( int x = (int)MathF.Floor( box.Mins.x / Square ); x <= (int)MathF.Floor( box.Maxs.x / Square ); x++ )
			for ( int y = (int)MathF.Floor( box.Mins.y / Square ); y <= (int)MathF.Floor( box.Maxs.y / Square ); y++ )
				yield return (x, y);
	}

	public void Add( int id, BBox box )
	{
		boxes[id] = box;
		foreach ( var square in SquaresUnder( box ) )
		{
			if ( !squares.TryGetValue( square, out var ids ) ) squares[square] = ids = new();
			ids.Add( id );
		}
	}

	public void Remove( int id )
	{
		foreach ( var square in SquaresUnder( boxes[id] ) ) squares[square].Remove( id );
		boxes.Remove( id );
	}

	public IEnumerable<int> Near( BBox area )
	{
		var seen = new HashSet<int>();
		foreach ( var square in SquaresUnder( area ) )
			if ( squares.TryGetValue( square, out var ids ) )
				foreach ( int id in ids )
					if ( Solids.Touch( boxes[id], area ) && seen.Add( id ) ) yield return id;
	}
}
