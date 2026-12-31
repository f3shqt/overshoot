namespace Overshoot;

public sealed class Ground
{
	public const float Cell = 100;
	/// <summary>Edits are whole steps so that every machine rebuilds exactly the same surface.</summary>
	public const float Step = .25f;
	public const float MinHeight = -600, MaxHeight = 3000;
	const float LastCellMargin = .001f;

	public int Cells { get; }
	public float Extent => Cells * Cell / 2;
	public int VertexCount => baseHeights.Length;
	public IReadOnlyDictionary<int, short> Edits => editSteps;

	int VerticesPerSide => Cells + 1;
	readonly float[] baseHeights;
	readonly bool[] solidCells;
	readonly Dictionary<int, short> editSteps = new();

	public Ground( int cells, Func<float, float, float> height, Func<float, float, bool> solid = null )
	{
		Cells = cells;
		baseHeights = new float[VerticesPerSide * VerticesPerSide];
		solidCells = new bool[cells * cells];
		for ( int y = 0; y <= cells; y++ )
			for ( int x = 0; x <= cells; x++ )
				baseHeights[Index( x, y )] = SnapToStep( height( PositionOf( x ), PositionOf( y ) ) );
		for ( int y = 0; y < cells; y++ )
			for ( int x = 0; x < cells; x++ )
				solidCells[y * cells + x] = solid == null || solid( PositionOf( x ) + Cell / 2, PositionOf( y ) + Cell / 2 );
	}

	static float SnapToStep( float height ) => MathF.Round( height / Step ) * Step;

	public float PositionOf( int index ) => index * Cell - Extent;
	internal int CellAt( float position ) => (int)MathF.Floor( (position + Extent) / Cell );

	public int Index( int x, int y ) => y * VerticesPerSide + x;
	internal (int X, int Y) VertexAt( int index ) => (index % VerticesPerSide, index / VerticesPerSide);
	public bool HasVertex( int x, int y ) => x >= 0 && y >= 0 && x <= Cells && y <= Cells;

	public float BaseHeight( int x, int y ) => baseHeights[Index( x, y )];
	public short EditSteps( int index ) => editSteps.TryGetValue( index, out short steps ) ? steps : (short)0;
	public float Height( int x, int y ) => BaseHeight( x, y ) + EditSteps( Index( x, y ) ) * Step;

	internal void Set( int index, short steps )
	{
		if ( steps == 0 ) editSteps.Remove( index );
		else editSteps[index] = steps;
	}

	public bool IsSolid( int cx, int cy ) => cx >= 0 && cy >= 0 && cx < Cells && cy < Cells && solidCells[cy * Cells + cx];
	public bool IsSolid( Vector3 point ) => IsSolid( CellAt( point.x ), CellAt( point.y ) );

	public float HeightAt( float x, float y ) => Sample( x, y, out _ );
	public float HeightAt( Vector3 point ) => HeightAt( point.x, point.y );

	public float Sample( float x, float y, out Vector3 normal )
	{
		float alongX = CellsFromEdge( x ), alongY = CellsFromEdge( y );
		int cellX = (int)alongX, cellY = (int)alongY;
		alongX -= cellX;
		alongY -= cellY;
		float corner00 = Height( cellX, cellY ), corner10 = Height( cellX + 1, cellY );
		float corner11 = Height( cellX + 1, cellY + 1 ), corner01 = Height( cellX, cellY + 1 );
		bool nearXSide = alongX >= alongY;
		float riseX = nearXSide ? corner10 - corner00 : corner11 - corner01;
		float riseY = nearXSide ? corner11 - corner10 : corner01 - corner00;
		normal = new Vector3( -riseX, -riseY, Cell ).Normal;
		return corner00 + riseX * alongX + riseY * alongY;
	}

	float CellsFromEdge( float position ) => Math.Clamp( (position + Extent) / Cell, 0, Cells - LastCellMargin );
}
