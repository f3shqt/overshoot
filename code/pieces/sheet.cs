namespace Overshoot;

/// <summary>A flat panel measured in inches. New paint replaces what lies under it, so no two colours ever share a plane.</summary>
public sealed class Sheet
{
	const float PastAnyPanel = 500;

	readonly record struct Cell( Vector2[] Ring, Color32 Tint, int Surface );
	List<Cell> cells = new();

	public Sheet() { }
	public Sheet( Color32 tint, params Vector2[] outline ) => AddMaterial( tint, outline );

	public void AddMaterial( Color32 tint, Vector2[] ring, int surface = 0 ) =>
		cells.Add( new( ConvexPolygon.Anticlockwise( ring ), tint, surface ) );

	public void Paint( Color32 tint, params Vector2[] shape ) => Replace( shape, tint );
	public void CutHole( Vector2[] shape ) => Replace( shape, null );

	public void PaintRectangle( Color32 tint, float x0, float y0, float x1, float y1 ) =>
		Paint( tint, ConvexPolygon.Rectangle( x0, y0, x1, y1 ) );

	/// <summary>Points along +X. A negative tip and width point it the other way.</summary>
	public void PaintChevron( Color32 tint, float armsStart, float width, float tip, float halfSpan )
	{
		foreach ( int side in Symmetry.BothSides )
			Paint( tint, new( armsStart, side * halfSpan ), new( armsStart + tip, 0 ),
				new( armsStart + tip + width, 0 ), new( armsStart + width, side * halfSpan ) );
	}

	public void PaintInsideEdge( Color32 tint, Vector2 from, Vector2 to, float width )
	{
		var way = (to - from).Normal;
		var inward = ConvexPolygon.InwardNormal( from, to ) * width;
		Vector2 start = from - way * PastAnyPanel, end = to + way * PastAnyPanel;
		Paint( tint, start, end, end + inward, start + inward );
	}

	void Replace( Vector2[] shape, Color32? tint )
	{
		var cutLines = ConvexPolygon.EdgesOf( ConvexPolygon.Anticlockwise( shape ) )
			.Select( edge => HalfPlane.InsideEdge( edge.From, edge.To ) ).ToArray();
		var replaced = new List<Cell>( cells.Count + 8 );
		foreach ( var cell in cells )
		{
			var (covered, uncovered) = CutOut( cell.Ring, cutLines );
			if ( covered == null )
			{
				replaced.Add( cell );
				continue;
			}
			replaced.AddRange( uncovered.Select( ring => cell with { Ring = ring } ) );
			if ( tint is Color32 paint ) replaced.Add( cell with { Ring = covered, Tint = paint } );
		}
		cells = replaced;
	}

	static (Vector2[] Covered, List<Vector2[]> Uncovered) CutOut( Vector2[] ring, HalfPlane[] cutLines )
	{
		var uncovered = new List<Vector2[]>();
		foreach ( var line in cutLines )
		{
			var (inside, outside) = ConvexPolygon.Split( ring, line );
			if ( outside != null ) uncovered.Add( outside );
			if ( inside == null ) return (null, uncovered);
			ring = inside;
		}
		return (ring, uncovered);
	}

	public void EmitLevel( Shell shell, float height ) => Emit( shell, point => new Vector3( point.x, point.y, height ) );
	public void Emit( Shell shell, Func<Vector2, Vector3> toPart ) => Emit( shell, ( _, point ) => toPart( point ) );
	public void Emit( Shell shell, Func<int, Vector2, Vector3> toPart )
	{
		foreach ( var cell in cells ) shell.Add( cell.Tint, cell.Ring.Select( point => toPart( cell.Surface, point ) ).ToArray() );
	}
}
