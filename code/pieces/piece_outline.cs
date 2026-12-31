namespace Overshoot;

public static class PieceOutline
{
	const float SmallPartThickness = .6f, MediumPartThickness = .8f, LargePartThickness = 1.6f, LargePartLength = 120;
	const float MinEdgeLength = .1f, SteepEdge = .9f, MarkingLift = .3f;
	static readonly Color32 White = new( 255, 255, 255, 255 );

	readonly record struct Edge( Vector3 From, Vector3 To );

	public static Facets Edges( PieceKind kind )
	{
		var info = PieceInfo.Of( kind );
		var facets = new Facets();
		float thickness = ThicknessFor( info );
		foreach ( var edge in EdgesOf( info ) ) AddBar( facets, edge, thickness );
		for ( int i = 0; i < facets.Vertices.Count; i++ ) facets.Vertices[i] = facets.Vertices[i] with { Color = White };
		return facets;
	}

	public static Facets EdgesAndMarkings( PieceKind kind )
	{
		var facets = Edges( kind );
		if ( PieceInfo.Of( kind ).IsProp ) return facets;
		var painted = PieceShapes.FacetsOf( kind ).Vertices;
		for ( int i = 0; i + 2 < painted.Count; i += 3 )
		{
			if ( !IsMarking( painted[i].Color ) ) continue;
			var lift = painted[i].Normal * MarkingLift;
			facets.Face( painted[i].Position + lift, painted[i + 1].Position + lift, painted[i + 2].Position + lift, White );
		}
		return facets;
	}

	static bool IsMarking( Color32 tint ) => IsSameColour( tint, Kit.Ivory ) || IsSameColour( tint, Kit.Lamp ) || IsSameColour( tint, Kit.Mint );

	static bool IsSameColour( Color32 a, Color32 b ) => a.r == b.r && a.g == b.g && a.b == b.b;

	static float ThicknessFor( PieceInfo info )
	{
		if ( !info.IsStructure ) return SmallPartThickness;
		return info.Size.x > LargePartLength ? LargePartThickness : MediumPartThickness;
	}

	static void AddBar( Facets facets, Edge edge, float thickness )
	{
		var way = edge.To - edge.From;
		if ( way.Length < MinEdgeLength ) return;
		var up = MathF.Abs( way.Normal.z ) > SteepEdge ? Vector3.Forward : Vector3.Up;
		var pose = new Transform( (edge.From + edge.To) / 2, Rotation.LookAt( way.Normal, up ) );
		facets.Box( pose, new Vector3( way.Length / 2 + thickness, thickness, thickness ), White, White );
	}

	static IEnumerable<Edge> EdgesOf( PieceInfo info )
	{
		if ( info.Kind == PieceKind.BankedTurn ) return BankedTurnEdges();
		if ( info.IsProp ) return Rectangle( info.Size, 0 ).Concat( FloorArrow( info.Size ) );
		if ( info.Rise > 0 ) return Rectangle( info.Size, 0 ).Concat( SlopeEdges( info.Size ) );
		if ( info.IsPad ) return Rectangle( info.Size, info.Size.z );
		return Rectangle( info.Size, 0 ).Concat( Rectangle( info.Size, info.Size.z ) ).Concat( Uprights( info.Size ) );
	}

	static IEnumerable<Edge> Rectangle( Vector3 size, float height ) =>
		ConvexPolygon.EdgesOf( ConvexPolygon.CentredRectangle( size.x / 2, size.y / 2 ) )
			.Select( edge => new Edge( new( edge.From.x, edge.From.y, height ), new( edge.To.x, edge.To.y, height ) ) );

	static IEnumerable<Edge> Uprights( Vector3 size )
	{
		float x = size.x / 2, y = size.y / 2;
		foreach ( var (sideX, sideY) in Symmetry.FourCorners )
			yield return new( new( sideX * x, sideY * y, 0 ), new( sideX * x, sideY * y, size.z ) );
	}

	static IEnumerable<Edge> FloorArrow( Vector3 size )
	{
		float back = size.x / 2 + 3, halfWidth = MathF.Min( 9, size.y / 2 * .5f );
		var tip = new Vector3( back + halfWidth, 0, 0 );
		yield return new( new( back, -halfWidth, 0 ), tip );
		yield return new( new( back, halfWidth, 0 ), tip );
	}

	static IEnumerable<Edge> SlopeEdges( Vector3 size )
	{
		float x = size.x / 2, y = size.y / 2, z = size.z;
		yield return new( new( x, -y, z ), new( x, y, z ) );
		foreach ( int side in Symmetry.BothSides )
		{
			yield return new( new( -x, side * y, 0 ), new( x, side * y, z ) );
			yield return new( new( x, side * y, 0 ), new( x, side * y, z ) );
		}
	}

	static IEnumerable<Edge> BankedTurnEdges()
	{
		for ( int segment = 0; segment < BankedTurn.Arc; segment++ )
		{
			float start = segment / (float)BankedTurn.Arc, end = (segment + 1) / (float)BankedTurn.Arc;
			Vector3 outerStart = BankedTurn.Point( start, 1 ), outerEnd = BankedTurn.Point( end, 1 );
			bool isRaised = outerStart.z + outerEnd.z > 1;
			yield return new( outerStart, outerEnd );
			if ( isRaised ) yield return new( outerStart.WithZ( 0 ), outerEnd.WithZ( 0 ) );
			yield return new( BankedTurn.Point( start, 0 ), BankedTurn.Point( end, 0 ) );
		}
		yield return new( BankedTurn.Point( 0, 0 ), BankedTurn.Point( 0, 1 ) );
		yield return new( BankedTurn.Point( 1, 0 ), BankedTurn.Point( 1, 1 ) );
		var highest = BankedTurn.Point( .5f, 1 );
		yield return new( highest.WithZ( 0 ), highest );
	}
}
