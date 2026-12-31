namespace Overshoot;

internal sealed class BuildPreviews
{
	const int GridHalfCells = 6, RingSides = 72, RingSidesPerInnerDash = 3;
	const float FlatNormalZ = .5f;
	const float GridLift = .8f, RingLift = 2, BoxLift = 2;
	const float GridHalfWidth = .4f, BoxHalfWidth = 1.2f, RingHalfWidth = 1.6f, InnerRingHalfWidth = .8f;
	const float FullWidthDistance = 700;

	static readonly Color GridTint = new( .65f, 1, .93f, .3f );
	static readonly Color BoxTint = new( 1, .74f, .28f, .9f );
	static readonly Color RestoreRingTint = new( 1, .74f, .28f, .85f ), RingTint = new( .55f, 1, .84f, .85f );

	readonly record struct GridPose( int X, int Y, float Height, int Revision, float HalfWidth );

	readonly Dictionary<PieceKind, List<PieceGhost>> ghosts = new();
	GameObject root;
	SurfaceLines grid, outline;
	GridPose? drawnGrid;

	GameObject Root
	{
		get
		{
			if ( !root.IsValid() )
			{
				root = new GameObject( true, "Build previews" ) { NetworkMode = NetworkMode.Never };
				ghosts.Clear();
				grid = outline = null;
			}
			return root;
		}
	}

	public void Destroy()
	{
		if ( root.IsValid() ) root.Destroy();
	}

	public void HideAll()
	{
		HideGhosts();
		HideGrid();
		HideOutline();
	}

	public void ShowGhosts( IReadOnlyList<Piece> pieces, Func<int, GhostLook> lookOf )
	{
		var parent = Root;
		var usedByKind = new Dictionary<PieceKind, int>();
		for ( int i = 0; i < pieces.Count; i++ )
		{
			var piece = pieces[i];
			if ( !ghosts.TryGetValue( piece.Kind, out var pool ) ) ghosts[piece.Kind] = pool = new();
			int used = usedByKind.GetValueOrDefault( piece.Kind );
			usedByKind[piece.Kind] = used + 1;
			if ( used == pool.Count ) pool.Add( PieceArt.Ghost( parent, piece.Kind ).GetComponent<PieceGhost>() );
			var ghost = pool[used];
			ghost.GameObject.Enabled = true;
			ghost.Place( piece.Position, piece.Rotation );
			ghost.Show( lookOf( i ) );
		}
		foreach ( var (kind, pool) in ghosts )
			for ( int i = usedByKind.GetValueOrDefault( kind ); i < pool.Count; i++ ) pool[i].GameObject.Enabled = false;
	}

	public void HideGhosts()
	{
		foreach ( var pool in ghosts.Values )
			foreach ( var ghost in pool )
				if ( ghost.IsValid() ) ghost.GameObject.Enabled = false;
	}

	public void ShowGrid( Course course, Aim aim )
	{
		if ( !aim.Hit || aim.Normal.z < FlatNormalZ )
		{
			HideGrid();
			return;
		}
		bool followsGround = aim.PieceId == 0 && !aim.OnWorkPlane;
		var pose = new GridPose( (int)MathF.Round( aim.Point.x / Placing.Grid ), (int)MathF.Round( aim.Point.y / Placing.Grid ),
			followsGround ? 0 : MathF.Round( aim.Point.z ), course.Revision, WidthOnScreen( GridHalfWidth, aim.Distance ) );
		if ( pose == drawnGrid ) return;
		drawnGrid = pose;
		if ( grid?.IsValid != true ) grid = new( Root, "Grid" );
		DrawGrid( course.Ground, pose, followsGround ? null : aim.Point.z );
	}

	void DrawGrid( Ground ground, GridPose pose, float? flatHeight )
	{
		Vector3 Crossing( int x, int y )
		{
			var point = new Vector3( (pose.X + x) * Placing.Grid, (pose.Y + y) * Placing.Grid, 0 );
			return point.WithZ( (flatHeight ?? ground.HeightAt( point )) + GridLift );
		}

		void Line( Vector3 from, Vector3 to )
		{
			var justInsideCell = (from + to) / 2 + new Vector3( .1f, .1f, 0 );
			if ( flatHeight != null || ground.IsSolid( justInsideCell ) ) grid.Line( from, to, pose.HalfWidth );
		}

		grid.Begin();
		for ( int i = -GridHalfCells; i <= GridHalfCells; i++ )
			for ( int j = -GridHalfCells; j < GridHalfCells; j++ )
			{
				bool outsideCircle = i * i + (j + .5f) * (j + .5f) > GridHalfCells * GridHalfCells;
				if ( outsideCircle ) continue;
				Line( Crossing( i, j ), Crossing( i, j + 1 ) );
				Line( Crossing( j, i ), Crossing( j + 1, i ) );
			}
		grid.End( GridTint );
	}

	public void HideGrid()
	{
		grid?.Hide();
		drawnGrid = null;
	}

	public void ShowBrush( Ground ground, GroundTool tool, Vector3 centre, float radius, float distance )
	{
		Vector3 OnRing( int side, float ringRadius )
		{
			float angle = side * MathF.Tau / RingSides;
			var point = centre + new Vector3( MathF.Cos( angle ) * ringRadius, MathF.Sin( angle ) * ringRadius, 0 );
			return point.WithZ( ground.HeightAt( point ) + RingLift );
		}

		var ring = BeginOutline();
		float halfStrengthRadius = radius / 2;
		for ( int i = 0; i < RingSides; i++ )
		{
			ring.Line( OnRing( i, radius ), OnRing( i + 1, radius ), WidthOnScreen( RingHalfWidth, distance ) );
			if ( i % RingSidesPerInnerDash == 0 ) ring.Line( OnRing( i, halfStrengthRadius ), OnRing( i + 1, halfStrengthRadius ), WidthOnScreen( InnerRingHalfWidth, distance ) );
		}
		ring.End( tool == GroundTool.Restore ? RestoreRingTint : RingTint );
	}

	public void ShowSelectionBox( Vector3 corner, Vector3 oppositeCorner, float distance )
	{
		var a = corner + Vector3.Up * BoxLift;
		var c = oppositeCorner.WithZ( a.z );
		var b = new Vector3( c.x, a.y, a.z );
		var d = new Vector3( a.x, c.y, a.z );
		var box = BeginOutline();
		foreach ( var (from, to) in new[] { (a, b), (b, c), (c, d), (d, a) } ) box.Line( from, to, WidthOnScreen( BoxHalfWidth, distance ) );
		box.End( BoxTint );
	}

	public void HideOutline() => outline?.Hide();

	SurfaceLines BeginOutline()
	{
		if ( outline?.IsValid != true ) outline = new( Root, "Brush" );
		outline.Begin();
		return outline;
	}

	static float WidthOnScreen( float halfWidth, float distance ) =>
		halfWidth * SurfaceLines.WidthScaleFor( MathF.Max( 1, distance / FullWidthDistance ) );
}
