namespace Overshoot;

/// <summary>An editable height field. Presets supply the base shape and only the edits are saved or sent.
/// Vertices run 0..Cells on both axes, centred on the origin. Each cell is split along its (0,0)-(1,1) diagonal.</summary>
public sealed class Ground
{
	public const float Cell = 100;
	/// <summary>Edits are whole steps so that every machine rebuilds exactly the same surface.</summary>
	public const float Step = .25f;
	public const float MinHeight = -600, MaxHeight = 3000;
	public int Cells { get; }
	public float Extent => Cells * Cell / 2;
	readonly float[] basis;
	readonly bool[] land;
	readonly Dictionary<int, short> edits = new();

	public Ground( int cells, Func<float, float, float> height, Func<float, float, bool> solid = null )
	{
		Cells = cells;
		basis = new float[(cells + 1) * (cells + 1)];
		land = new bool[cells * cells];
		for ( int y = 0; y <= cells; y++ )
			for ( int x = 0; x <= cells; x++ )
				basis[y * (cells + 1) + x] = Snap( height( X( x ), X( y ) ) );
		for ( int y = 0; y < cells; y++ )
			for ( int x = 0; x < cells; x++ )
				land[y * cells + x] = solid == null || solid( X( x ) + Cell / 2, X( y ) + Cell / 2 );
	}

	static float Snap( float h ) => MathF.Round( h / Step ) * Step;
	public float X( int index ) => index * Cell - Extent;
	public int Index( int x, int y ) => y * (Cells + 1) + x;
	public bool Inside( int x, int y ) => x >= 0 && y >= 0 && x <= Cells && y <= Cells;
	public int Vertices => basis.Length;
	public float Base( int x, int y ) => basis[Index( x, y )];
	public short Edit( int index ) => edits.TryGetValue( index, out var d ) ? d : (short)0;
	public float Height( int x, int y ) => basis[Index( x, y )] + Edit( Index( x, y ) ) * Step;
	public IReadOnlyDictionary<int, short> Edits => edits;

	internal void Set( int index, short steps )
	{
		if ( steps == 0 ) edits.Remove( index );
		else edits[index] = steps;
	}

	/// <summary>False over the gaps between floating islands and beyond the edge.</summary>
	public bool Solid( int cx, int cy ) => cx >= 0 && cy >= 0 && cx < Cells && cy < Cells && land[cy * Cells + cx];
	public bool Solid( Vector3 p ) => Solid( (int)MathF.Floor( (p.x + Extent) / Cell ), (int)MathF.Floor( (p.y + Extent) / Cell ) );

	public float HeightAt( float x, float y ) => Sample( x, y, out _ );
	public float HeightAt( Vector3 p ) => Sample( p.x, p.y, out _ );

	public float Sample( float x, float y, out Vector3 normal )
	{
		float u = Math.Clamp( (x + Extent) / Cell, 0, Cells - .001f ), v = Math.Clamp( (y + Extent) / Cell, 0, Cells - .001f );
		int i = (int)u, j = (int)v;
		u -= i;
		v -= j;
		float a = Height( i, j ), b = Height( i + 1, j ), c = Height( i + 1, j + 1 ), d = Height( i, j + 1 );
		float dx = u >= v ? b - a : c - d, dy = u >= v ? c - b : d - a;
		normal = new Vector3( -dx, -dy, Cell ).Normal;
		return a + dx * u + dy * v;
	}
}
