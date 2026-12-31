namespace Overshoot;

readonly record struct BayLayout
{
	public const float WholeSide = 500;

	public float BayWidth { get; init; }
	public float BayHeight { get; init; }
	public float FrameWidth { get; init; }
	public float TopRailWidth { get; init; }
	public float Depth { get; init; }
	public float BoltRadius { get; init; }
}

/// <summary>The frames, recessed bays and bolts that every part is built from. Nothing on a side stands proud of it,
/// so parts that touch never fight over a surface.</summary>
static class Steelwork
{
	const float MinBayWidth = 9, MinBayHeight = 6;
	const float MinTopFacing = .2f, MinSillFacing = .5f;
	const int BoltSides = 6, MaxBoltedCorners = 5;

	public static void AddBox( Shell shell, Vector3 size, BayLayout layout )
	{
		float x = size.x / 2, y = size.y / 2;
		AddSide( shell, Wall.FacingRight( y ), ConvexPolygon.StandingRectangle( x, size.z ), layout );
		AddSide( shell, Wall.FacingLeft( y ), ConvexPolygon.StandingRectangle( x, size.z ), layout );
		AddSide( shell, Wall.FacingForward( x ), ConvexPolygon.StandingRectangle( y, size.z ), layout );
		AddSide( shell, Wall.FacingBackward( x ), ConvexPolygon.StandingRectangle( y, size.z ), layout );
		AddBottom( shell, ConvexPolygon.CentredRectangle( x, y ) );
	}

	public static void AddBelowSlope( Shell shell, Vector3 size, BayLayout web, BayLayout back )
	{
		float x = size.x / 2, y = size.y / 2;
		AddSide( shell, Wall.FacingRight( y ), new Vector2[] { new( -x, 0 ), new( x, 0 ), new( x, size.z ) }, web );
		AddSide( shell, Wall.FacingLeft( y ), new Vector2[] { new( -x, 0 ), new( x, 0 ), new( -x, size.z ) }, web );
		AddSide( shell, Wall.FacingForward( x ), ConvexPolygon.StandingRectangle( y, size.z ), back );
		AddBottom( shell, ConvexPolygon.CentredRectangle( x, y ) );
	}

	public static void AddBottom( Shell shell, Vector2[] ring ) =>
		shell.Add( Kit.Frame, ring.Reverse().Select( p => new Vector3( p.x, p.y, 0 ) ).ToArray() );

	public static void AddSide( Shell shell, Wall wall, Vector2[] outline, BayLayout layout )
	{
		var sheet = new Sheet( Kit.Frame, outline );
		foreach ( var (from, to) in ConvexPolygon.EdgesOf( outline ) )
			if ( IsTopEdge( from, to ) ) sheet.PaintInsideEdge( Kit.Steel, from, to, layout.TopRailWidth * .75f );
		foreach ( var bay in BaysIn( outline, layout ) )
		{
			var hole = ConvexPolygon.WithCutCorners( bay, layout.FrameWidth * .8f );
			var bed = ConvexPolygon.Shrunk( hole, layout.Depth );
			if ( bed == null ) continue;
			sheet.CutHole( hole );
			AddRecess( shell, wall, hole, bed, layout.Depth );
			AddCornerBolts( shell, wall, bay, bed, layout );
		}
		sheet.Emit( shell, wall.At );
	}

	static bool IsTopEdge( Vector2 from, Vector2 to ) => ConvexPolygon.OutwardNormal( from, to ).y > MinTopFacing;

	static IEnumerable<Vector2[]> BaysIn( Vector2[] outline, BayLayout layout )
	{
		var insideFrame = ConvexPolygon.EdgesOf( outline ).Select( edge => HalfPlane.InsideEdge(
			edge.From, edge.To, IsTopEdge( edge.From, edge.To ) ? layout.TopRailWidth : layout.FrameWidth ) );
		var opening = ConvexPolygon.Within( outline, insideFrame );
		if ( opening == null ) yield break;

		var extent = ConvexPolygon.ExtentOf( outline );
		int columns = NearestCount( extent.Width, layout.BayWidth ), rows = NearestCount( extent.Height, layout.BayHeight );
		float width = extent.Width / columns, height = extent.Height / rows, halfStrut = layout.FrameWidth * .6f;

		IEnumerable<HalfPlane> BetweenStruts( int column, int row )
		{
			if ( column > 0 ) yield return HalfPlane.RightOf( extent.Left + width * column + halfStrut );
			if ( column < columns - 1 ) yield return HalfPlane.LeftOf( extent.Left + width * (column + 1) - halfStrut );
			if ( row > 0 ) yield return HalfPlane.Above( extent.Bottom + height * row + halfStrut );
			if ( row < rows - 1 ) yield return HalfPlane.Below( extent.Bottom + height * (row + 1) - halfStrut );
		}

		for ( int column = 0; column < columns; column++ )
			for ( int row = 0; row < rows; row++ )
				if ( ConvexPolygon.Within( opening, BetweenStruts( column, row ) ) is { } bay && IsWorthRecessing( bay ) )
					yield return bay;
	}

	static int NearestCount( float length, float each ) => Math.Max( 1, (int)MathF.Round( length / each ) );

	static bool IsWorthRecessing( Vector2[] bay )
	{
		var extent = ConvexPolygon.ExtentOf( bay );
		return extent.Width >= MinBayWidth && extent.Height >= MinBayHeight;
	}

	static void AddRecess( Shell shell, Wall wall, Vector2[] hole, Vector2[] bed, float depth )
	{
		for ( int i = 0; i < hole.Length; i++ )
		{
			int next = (i + 1) % hole.Length;
			bool isSill = (hole[next] - hole[i]).Normal.x > MinSillFacing;
			shell.Add( isSill ? Kit.Plate : Kit.Gap,
				wall.At( hole[i] ), wall.At( hole[next] ), wall.Sunk( bed[next], depth ), wall.Sunk( bed[i], depth ) );
		}
		shell.Add( Kit.Marine, bed.Select( p => wall.Sunk( p, depth ) ).ToArray() );
	}

	static void AddCornerBolts( Shell shell, Wall wall, Vector2[] bay, Vector2[] bed, BayLayout layout )
	{
		if ( layout.BoltRadius <= 0 || ConvexPolygon.ExtentOf( bed ).Height < layout.BoltRadius * 8 ) return;
		var centres = ConvexPolygon.Shrunk( bay, layout.Depth + layout.FrameWidth * .45f + layout.BoltRadius );
		if ( centres == null || centres.Length > MaxBoltedCorners ) return;
		foreach ( var centre in centres ) AddBolt( shell, wall, centre, layout.BoltRadius, layout.Depth, layout.Depth * .35f );
	}

	public static void AddBolt( Shell shell, Wall wall, Vector2 centre, float radius, float baseDepth, float topDepth ) =>
		AddRaisedPlate( shell, wall, ConvexPolygon.Regular( centre, radius, BoltSides ), baseDepth, topDepth, Kit.Frame, Kit.Steel );

	public static void AddRaisedPlate( Shell shell, Wall wall, Vector2[] ring, float baseDepth, float topDepth, Color32 side, Color32 top )
	{
		foreach ( var (from, to) in ConvexPolygon.EdgesOf( ring ) )
			shell.Add( side, wall.Sunk( from, baseDepth ), wall.Sunk( to, baseDepth ), wall.Sunk( to, topDepth ), wall.Sunk( from, topDepth ) );
		shell.Add( top, ring.Select( p => wall.Sunk( p, topDepth ) ).ToArray() );
	}
}
