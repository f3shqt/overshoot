namespace Overshoot;

public readonly record struct RestoredCourse( Course Course, int DroppedCount );

public static class CourseRestorer
{
	const float MaxDistanceFromOrigin = 1e6f;
	const float HeightTolerance = .01f;

	public static RestoredCourse Restore( CourseState state, WorldPreset preset )
	{
		var course = new Course( preset );
		var pieces = FittingPieces( state.Pieces, course );
		var ground = FittingGround( state.Ground, course.Ground );
		var hiddenScenery = RemovableScenery( state.HiddenScenery, preset );
		course.Apply( new Change { Added = pieces, Terrain = ground, HiddenScenery = hiddenScenery } );
		course.Resume( state.Revision, state.NextId );
		int savedCount = state.Pieces.Length + state.Ground.Length + state.HiddenScenery.Length;
		return new( course, savedCount - (pieces.Length + ground.Length + hiddenScenery.Length) );
	}

	public static Change ChangeBetween( Course from, Course to )
	{
		var editedVertices = from.Ground.Edits.Keys.Union( to.Ground.Edits.Keys );
		return new Change
		{
			Removed = from.Pieces.Values.Where( piece => to.Find( piece.Id ) != piece ).ToArray(),
			Added = to.Pieces.Values.Where( piece => from.Find( piece.Id ) != piece ).ToArray(),
			Terrain = editedVertices.Select( vertex => new GroundEdit( vertex, from.Ground.EditSteps( vertex ), to.Ground.EditSteps( vertex ) ) )
				.Where( edit => edit.StepsBefore != edit.StepsAfter ).ToArray(),
			HiddenScenery = to.HiddenScenery.Except( from.HiddenScenery ).ToArray(),
			ShownScenery = from.HiddenScenery.Except( to.HiddenScenery ).ToArray()
		};
	}

	static Piece[] FittingPieces( Piece[] pieces, Course course )
	{
		var fitting = new Dictionary<int, Piece>();
		foreach ( var piece in pieces )
			if ( fitting.Count < Course.MaxPieces && IsWellFormed( piece ) && IsInsideWorld( piece, course ) ) fitting.TryAdd( piece.Id, piece );
		RemovePiecesWithoutMount( fitting );
		return fitting.Values.ToArray();
	}

	static bool IsWellFormed( Piece piece ) =>
		piece.Id is >= 1 and < CourseState.IdLimit
		&& piece.Mount >= 0 && piece.Mount != piece.Id
		&& PieceInfo.IsKnown( piece.Kind )
		&& piece.IsFinite
		&& piece.HasUnitRotation
		&& piece.Position.Length <= MaxDistanceFromOrigin;

	static bool IsInsideWorld( Piece piece, Course course )
	{
		var bounds = Solids.Bounds( piece );
		return !course.IsOutOfBounds( bounds ) && !course.IsTooLow( bounds );
	}

	static void RemovePiecesWithoutMount( Dictionary<int, Piece> pieces )
	{
		Piece[] orphans;
		do
		{
			orphans = pieces.Values.Where( piece => piece.IsMounted && !pieces.ContainsKey( piece.Mount ) ).ToArray();
			foreach ( var orphan in orphans ) pieces.Remove( orphan.Id );
		}
		while ( orphans.Length > 0 );
	}

	static GroundEdit[] FittingGround( GroundOffset[] offsets, Ground ground )
	{
		var stepsByVertex = new Dictionary<int, short>();
		foreach ( var (vertex, steps) in offsets )
			if ( steps != 0 && IsReachable( ground, vertex, steps ) ) stepsByVertex.TryAdd( vertex, steps );
		return stepsByVertex.Select( entry => new GroundEdit( entry.Key, 0, entry.Value ) ).ToArray();
	}

	static bool IsReachable( Ground ground, int vertex, short steps )
	{
		if ( vertex < 0 || vertex >= ground.VertexCount ) return false;
		var (x, y) = ground.VertexAt( vertex );
		float height = ground.BaseHeight( x, y ) + steps * Ground.Step;
		return height >= Ground.MinHeight - HeightTolerance && height <= Ground.MaxHeight + HeightTolerance;
	}

	static int[] RemovableScenery( int[] indices, WorldPreset preset ) =>
		indices.Where( index => index >= 0 && index < preset.Scenery.Count && preset.Scenery[index].Removable ).Distinct().ToArray();
}
