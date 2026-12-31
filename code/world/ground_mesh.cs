namespace Overshoot;

internal sealed class GroundMesh
{
	const int CellsPerChunk = 16;
	const float NoRimNearby = 1000, Diagonal = 1.414f;
	const float MinIslandThickness = 40, MaxIslandThickness = 560;
	const float LipHeight = 16;
	const float MarkingClearance = .4f;
	const float MinFaceSize = .01f;

	readonly record struct Corner( Vector3 Position, float[] CoatDistances );

	readonly WorldLook look;
	readonly Ground ground;
	readonly bool isFloating;
	readonly int verticesAcross;
	readonly HashSet<(int From, int To)> floatingEdges = new();
	readonly float[] cellsFromRim;

	public GroundMesh( WorldLook look, Ground ground )
	{
		this.look = look;
		this.ground = ground;
		isFloating = look.Preset.Land != null;
		verticesAcross = ground.Cells + 1;
		if ( !isFloating ) return;
		CollectEdges();
		cellsFromRim = MeasureCellsFromRim();
	}

	public int ChunksAcross => (ground.Cells + CellsPerChunk - 1) / CellsPerChunk;

	void CollectEdges()
	{
		for ( int y = 0; y < ground.Cells; y++ )
			for ( int x = 0; x < ground.Cells; x++ )
				foreach ( var (a, b, c) in CellTriangles( x, y ) )
				{
					floatingEdges.Add( (a, b) );
					floatingEdges.Add( (b, c) );
					floatingEdges.Add( (c, a) );
				}
	}

	bool IsRim( int from, int to ) => !floatingEdges.Contains( (to, from) );

	float[] MeasureCellsFromRim()
	{
		var distances = new float[verticesAcross * verticesAcross];
		Array.Fill( distances, NoRimNearby );
		foreach ( var (from, to) in floatingEdges )
			if ( IsRim( from, to ) ) distances[from] = distances[to] = 0;

		// Two sweeps are not exact, but enough for a rounded underside.
		for ( int y = 0; y < verticesAcross; y++ )
			for ( int x = 0; x < verticesAcross; x++ ) SpreadFromNeighbours( x, y, -1 );
		for ( int y = verticesAcross - 1; y >= 0; y-- )
			for ( int x = verticesAcross - 1; x >= 0; x-- ) SpreadFromNeighbours( x, y, 1 );
		return distances;

		void SpreadFromNeighbours( int x, int y, int side )
		{
			int vertex = ground.Index( x, y );
			foreach ( var (dx, dy, length) in new[] { (side, 0, 1f), (0, side, 1f), (side, side, Diagonal), (-side, side, Diagonal) } )
				if ( ground.HasVertex( x + dx, y + dy ) )
					distances[vertex] = MathF.Min( distances[vertex], distances[ground.Index( x + dx, y + dy )] + length );
		}
	}

	public IEnumerable<int> ChunksTouching( int vertex )
	{
		var (x, y) = ground.VertexAt( vertex );
		for ( int row = Math.Max( 0, y - 1 ) / CellsPerChunk; row <= Math.Min( ground.Cells - 1, y ) / CellsPerChunk; row++ )
			for ( int column = Math.Max( 0, x - 1 ) / CellsPerChunk; column <= Math.Min( ground.Cells - 1, x ) / CellsPerChunk; column++ )
				yield return row * ChunksAcross + column;
	}

	IEnumerable<(int A, int B, int C)> CellTriangles( int x, int y )
	{
		int southWest = ground.Index( x, y ), southEast = southWest + 1, northWest = ground.Index( x, y + 1 ), northEast = northWest + 1;
		if ( ground.IsSolid( x, y ) )
		{
			yield return (southWest, southEast, northEast);
			yield return (southWest, northEast, northWest);
			yield break;
		}
		if ( !isFloating ) yield break;

		bool west = ground.IsSolid( x - 1, y ), east = ground.IsSolid( x + 1, y ), south = ground.IsSolid( x, y - 1 ), north = ground.IsSolid( x, y + 1 );
		if ( west && south && !east && !north ) yield return (southWest, southEast, northWest);
		else if ( east && south && !west && !north ) yield return (southWest, southEast, northEast);
		else if ( east && north && !west && !south ) yield return (southEast, northEast, northWest);
		else if ( west && north && !east && !south ) yield return (southWest, northEast, northWest);
	}

	Vector3 TopOf( int vertex )
	{
		var (x, y) = ground.VertexAt( vertex );
		return new Vector3( ground.PositionOf( x ), ground.PositionOf( y ), ground.Height( x, y ) );
	}

	Vector3 UndersideOf( int vertex )
	{
		var (x, y) = ground.VertexAt( vertex );
		float rimDistance = cellsFromRim[vertex];
		float thickness = MathF.Min( MaxIslandThickness, 80 + 105 * MathF.Pow( rimDistance, .82f ) ) * (.78f + .44f * Shape.ZeroToOne( x, y, 303 ));
		float height = MathF.Min( ground.BaseHeight( x, y ) - thickness, ground.Height( x, y ) - MinIslandThickness );
		var inward = rimDistance < 2 ? DirectionFromRim( x, y ) : Vector2.Zero;
		if ( inward.Length > .01f ) inward = inward.Normal * (rimDistance < 1 ? 26 + 30 * Shape.ZeroToOne( x, y, 71 ) : 12);
		return new Vector3( ground.PositionOf( x ) + inward.x, ground.PositionOf( y ) + inward.y, height );
	}

	Vector2 DirectionFromRim( int x, int y )
	{
		float RimDistanceAt( int column, int row ) => ground.HasVertex( column, row ) ? cellsFromRim[ground.Index( column, row )] : 0;
		return new Vector2( RimDistanceAt( x + 1, y ) - RimDistanceAt( x - 1, y ), RimDistanceAt( x, y + 1 ) - RimDistanceAt( x, y - 1 ) );
	}

	public Facets BuildChunk( int chunk )
	{
		var mesh = new Facets();
		int firstX = chunk % ChunksAcross * CellsPerChunk, firstY = chunk / ChunksAcross * CellsPerChunk;
		var corners = new Dictionary<int, Corner>();
		Corner CornerAt( int vertex )
		{
			if ( corners.TryGetValue( vertex, out var known ) ) return known;
			var position = TopOf( vertex );
			return corners[vertex] = new( position, look.CoatsFromTopDown.Select( coat => coat.SignedDistance( position ) ).ToArray() );
		}

		for ( int y = firstY; y < Math.Min( firstY + CellsPerChunk, ground.Cells ); y++ )
			for ( int x = firstX; x < Math.Min( firstX + CellsPerChunk, ground.Cells ); x++ )
			{
				int half = 0;
				foreach ( var (a, b, c) in CellTriangles( x, y ) )
				{
					int shade = (int)(Shape.ZeroToOne( x * 2 + half++, y, 12 ) * 13) - 6;
					AddTop( mesh, CornerAt( a ), CornerAt( b ), CornerAt( c ), shade );
					if ( isFloating ) AddUndersideAndCliffs( mesh, a, b, c, shade );
				}
			}
		foreach ( var marking in look.Markings ) AddMarking( mesh, marking, firstX, firstY );
		return mesh;
	}

	void AddTop( Facets mesh, Corner a, Corner b, Corner c, int shade )
	{
		mesh.AddCollisionTriangle( a.Position, b.Position, c.Position );
		var normal = Vector3.Cross( b.Position - a.Position, c.Position - a.Position ).Normal;
		AddPainted( mesh, new() { a, b, c }, normal, shade );
	}

	void AddUndersideAndCliffs( Facets mesh, int a, int b, int c, int shade )
	{
		mesh.Face( UndersideOf( a ), UndersideOf( c ), UndersideOf( b ), look.Cliff, shade * 2 - 20, true );
		AddCliff( mesh, a, b, shade );
		AddCliff( mesh, b, c, shade );
		AddCliff( mesh, c, a, shade );
	}

	void AddCliff( Facets mesh, int from, int to, int shade )
	{
		if ( !IsRim( from, to ) ) return;
		static Vector3 LipBetween( Vector3 top, Vector3 underside ) => Vector3.Lerp( top, underside, LipHeight / MathF.Max( LipHeight + 1, top.z - underside.z ) );

		Vector3 topFrom = TopOf( from ), topTo = TopOf( to ), underFrom = UndersideOf( from ), underTo = UndersideOf( to );
		Vector3 lipFrom = LipBetween( topFrom, underFrom ), lipTo = LipBetween( topTo, underTo );
		mesh.Quad( lipFrom, lipTo, topTo, topFrom, look.Lip, shade - 6, true );
		mesh.Face( underFrom, underTo, lipTo, look.Cliff, shade * 2 - 4, true );
		mesh.Face( underFrom, lipTo, lipFrom, look.Cliff, shade * 2 + 6, true );
	}

	void AddPainted( Facets mesh, List<Corner> uncovered, Vector3 normal, int shade )
	{
		for ( int coat = 0; coat < look.CoatsFromTopDown.Length && uncovered.Count >= 3; coat++ )
		{
			if ( !uncovered.Any( corner => IsCovered( corner, coat ) ) ) continue;
			var (covered, rest) = SplitAtCoatEdge( uncovered, coat );
			AddFan( mesh, covered, look.CoatsFromTopDown[coat].Tint, normal, shade );
			uncovered = rest;
		}
		AddFan( mesh, uncovered, look.Ground, normal, shade );
	}

	static bool IsCovered( Corner corner, int coat ) => corner.CoatDistances[coat] < 0;

	static (List<Corner> Covered, List<Corner> Uncovered) SplitAtCoatEdge( List<Corner> corners, int coat )
	{
		var covered = new List<Corner>();
		var uncovered = new List<Corner>();
		for ( int i = 0; i < corners.Count; i++ )
		{
			Corner corner = corners[i], next = corners[(i + 1) % corners.Count];
			bool cornerCovered = IsCovered( corner, coat ), nextCovered = IsCovered( next, coat );
			(cornerCovered ? covered : uncovered).Add( corner );
			if ( cornerCovered == nextCovered ) continue;
			// Always measured from the covered end, so both triangles on an edge cut it at the same spot.
			var cut = cornerCovered ? CutBetween( corner, next, coat ) : CutBetween( next, corner, coat );
			covered.Add( cut );
			uncovered.Add( cut );
		}
		return (covered, uncovered);
	}

	static Corner CutBetween( Corner covered, Corner uncovered, int coat )
	{
		float share = covered.CoatDistances[coat] / (covered.CoatDistances[coat] - uncovered.CoatDistances[coat]);
		var distances = covered.CoatDistances.Select( ( distance, i ) => Easing.Mix( distance, uncovered.CoatDistances[i], share ) ).ToArray();
		return new Corner( Vector3.Lerp( covered.Position, uncovered.Position, share ), distances );
	}

	static void AddFan( Facets mesh, List<Corner> corners, GroundTint tint, Vector3 normal, int shade )
	{
		if ( corners.Count < 3 ) return;
		var sum = Vector3.Zero;
		foreach ( var corner in corners ) sum += corner.Position;
		var colour = tint( sum / corners.Count, normal );
		for ( int i = 1; i < corners.Count - 1; i++ )
			AddUnlessSliver( mesh, corners[0].Position, corners[i].Position, corners[i + 1].Position, colour, shade );
	}

	static void AddUnlessSliver( Facets mesh, Vector3 a, Vector3 b, Vector3 c, Color32 colour, int shade = 0 )
	{
		if ( !IsSliver( a, b, c ) ) mesh.Face( a, b, c, colour, shade );
	}

	static bool IsSliver( Vector3 a, Vector3 b, Vector3 c ) => Vector3.Cross( b - a, c - a ).LengthSquared < MinFaceSize;

	void AddMarking( Facets mesh, Marking marking, int firstX, int firstY )
	{
		const float chunkSize = CellsPerChunk * Ground.Cell;
		if ( !MayTouch( marking, ground.PositionOf( firstX ), ground.PositionOf( firstY ), chunkSize ) ) return;
		var outline = OutlineOf( marking );
		for ( int y = firstY; y < firstY + CellsPerChunk; y++ )
			for ( int x = firstX; x < firstX + CellsPerChunk; x++ )
			{
				float cellX = ground.PositionOf( x ), cellY = ground.PositionOf( y );
				if ( !ground.IsSolid( x, y ) || !MayTouch( marking, cellX, cellY, Ground.Cell ) ) continue;
				var inCell = ClipToCell( outline, cellX, cellY );
				// The two halves of a cell may tilt differently.
				AddOnGround( mesh, Polygon.ClipToPositive( inCell, p => p.x - p.y - (cellX - cellY) ), marking.Tint );
				AddOnGround( mesh, Polygon.ClipToPositive( inCell, p => p.y - p.x - (cellY - cellX) ), marking.Tint );
			}
	}

	static bool MayTouch( Marking marking, float minX, float minY, float size )
	{
		float radius = marking.Half.Length;
		return marking.Centre.x + radius >= minX && marking.Centre.x - radius <= minX + size
			&& marking.Centre.y + radius >= minY && marking.Centre.y - radius <= minY + size;
	}

	static Vector3[] OutlineOf( Marking marking )
	{
		var rotation = Rotation.FromYaw( marking.Yaw );
		Vector3 CornerAt( float x, float y ) => new Vector3( marking.Centre.x, marking.Centre.y, 0 ) + rotation * new Vector3( x * marking.Half.x, y * marking.Half.y, 0 );
		return new[] { CornerAt( -1, -1 ), CornerAt( 1, -1 ), CornerAt( 1, 1 ), CornerAt( -1, 1 ) };
	}

	static List<Vector3> ClipToCell( IReadOnlyList<Vector3> outline, float cellX, float cellY )
	{
		var clipped = Polygon.ClipToPositive( outline, p => p.x - cellX );
		clipped = Polygon.ClipToPositive( clipped, p => cellX + Ground.Cell - p.x );
		clipped = Polygon.ClipToPositive( clipped, p => p.y - cellY );
		return Polygon.ClipToPositive( clipped, p => cellY + Ground.Cell - p.y );
	}

	void AddOnGround( Facets mesh, List<Vector3> flat, Color32 tint )
	{
		var draped = flat.Select( point => point.WithZ( ground.HeightAt( point ) + MarkingClearance ) ).ToArray();
		foreach ( var (a, b, c) in Polygon.Triangles( draped ) )
			AddUnlessSliver( mesh, a, b, c, tint );
	}
}
