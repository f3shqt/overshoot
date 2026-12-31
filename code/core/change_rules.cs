namespace Overshoot;

internal sealed class ChangeRules
{
	public const string UnderGround = "Under the ground", TooLow = "Too low";
	const string Outdated = "Someone changed that first", TooMuchGround = "Too much ground at once";
	const float ToeDepth = 2, PadOverlapSkin = 1.5f, HeightTolerance = .01f;
	static readonly float[] BurialCheckpoints = { 0, .49f, -.49f };

	readonly Course course;
	readonly Change change;
	readonly IReadOnlyList<BBox> riderBodies;
	readonly HashSet<int> removedIds, addedIds;

	ChangeRules( Course course, Change change, IReadOnlyList<BBox> riderBodies )
	{
		this.course = course;
		this.change = change;
		this.riderBodies = riderBodies;
		removedIds = change.Removed.Select( piece => piece.Id ).ToHashSet();
		addedIds = change.Added.Select( piece => piece.Id ).ToHashSet();
	}

	public static string FindProblem( Course course, Change change, IReadOnlyList<BBox> riderBodies )
	{
		if ( FindSizeProblem( change ) is string problem ) return problem;
		var rules = new ChangeRules( course, change, riderBodies );
		return rules.FindRecordProblem() ?? rules.FindPlacementProblem() ?? rules.FindGroundProblem() ?? rules.FindSceneryProblem();
	}

	static string FindSizeProblem( Change change )
	{
		if ( change == null || change.IsEmpty ) return "Nothing to change";
		if ( change.Added.Length > Change.MaxPieces || change.Removed.Length > Change.MaxPieces ) return "Too many pieces at once";
		if ( change.Terrain.Length > Change.MaxTerrain || change.HiddenScenery.Length > Change.MaxScenery || change.ShownScenery.Length > Change.MaxScenery ) return TooMuchGround;
		return null;
	}

	string FindRecordProblem()
	{
		if ( removedIds.Count != change.Removed.Length || !change.Removed.All( IsUpToDate ) ) return Outdated;
		if ( course.Pieces.Count - removedIds.Count + change.Added.Length > Course.MaxPieces ) return "This world is full";
		if ( addedIds.Count != change.Added.Length || !change.Added.All( HasUsableId ) ) return Outdated;
		if ( removedIds.Count > 0 && course.Pieces.Values.Any( LosesItsMount ) ) return "Something is fixed to that";
		return null;
	}

	bool IsUpToDate( Piece removed ) => course.Pieces.TryGetValue( removed.Id, out var current ) && current == removed;

	bool HasUsableId( Piece added ) => added.Id != 0 && added.Id < course.NextId && !Remains( added.Id );

	bool LosesItsMount( Piece piece ) => piece.IsMounted && !removedIds.Contains( piece.Id ) && removedIds.Contains( piece.Mount ) && !addedIds.Contains( piece.Mount );

	bool Remains( int id ) => course.Pieces.ContainsKey( id ) && !removedIds.Contains( id );

	string FindPlacementProblem()
	{
		var boxes = change.Added.Select( Solids.Bounds ).ToArray();
		for ( int i = 0; i < boxes.Length; i++ )
			if ( FindPlacementProblem( i, boxes ) is string problem ) return problem;
		return null;
	}

	string FindPlacementProblem( int index, BBox[] boxes )
	{
		var piece = change.Added[index];
		var box = boxes[index];
		if ( piece.IsMounted && !HasMount( piece ) ) return "Nothing to fix it to";
		if ( course.IsOutOfBounds( box ) ) return "Out of bounds";
		if ( course.IsTooLow( box ) ) return TooLow;
		if ( piece.Info.IsStructure && IsBuried( piece ) ) return UnderGround;
		if ( course.Near( box ).Any( other => !removedIds.Contains( other.Id ) && Clash( piece, other ) ) ) return "Blocked";
		for ( int i = 0; i < index; i++ )
			if ( Solids.Touch( box, boxes[i] ) && Clash( piece, change.Added[i] ) ) return "Pieces overlap";
		if ( riderBodies != null && !piece.Info.IsPad && riderBodies.Any( body => Solids.Overlap( piece, body ) ) ) return "Someone is in the way";
		return null;
	}

	bool HasMount( Piece piece ) => piece.Mount != piece.Id && (addedIds.Contains( piece.Mount ) || Remains( piece.Mount ));

	bool IsBuried( Piece piece )
	{
		var size = piece.Info.Size;
		return !BurialCheckpoints.Any( share => IsExposed( piece.Position + piece.Rotation * new Vector3( size.x * share, 0, size.z ) ) );
	}

	bool IsExposed( Vector3 point ) => !course.Ground.IsSolid( point ) || point.z > course.Ground.HeightAt( point ) + ToeDepth;

	static bool Clash( Piece a, Piece b )
	{
		if ( a.Mount == b.Id || b.Mount == a.Id ) return false;
		bool bothPads = a.Info.IsPad && b.Info.IsPad, padOnStructure = a.Info.IsPad != b.Info.IsPad;
		return !padOnStructure && Solids.Overlap( a, b, bothPads ? PadOverlapSkin : Solids.TouchSkin );
	}

	string FindGroundProblem()
	{
		var ground = course.Ground;
		var checkedVertices = new HashSet<int>();
		foreach ( var edit in change.Terrain )
		{
			if ( (uint)edit.Vertex >= ground.VertexCount || !checkedVertices.Add( edit.Vertex ) || ground.EditSteps( edit.Vertex ) != edit.StepsBefore ) return "The ground changed";
			var (x, y) = ground.VertexAt( edit.Vertex );
			float height = ground.BaseHeight( x, y ) + edit.StepsAfter * Ground.Step;
			var (low, high) = course.VertexRange( x, y );
			if ( height < low - HeightTolerance || height > high + HeightTolerance ) return "A build is in the way";
		}
		return null;
	}

	string FindSceneryProblem()
	{
		var checkedScenery = new HashSet<int>();
		if ( !change.HiddenScenery.All( index => IsRemovable( index ) && !course.HiddenScenery.Contains( index ) && checkedScenery.Add( index ) ) ) return "Already cleared";
		if ( !change.ShownScenery.All( index => course.HiddenScenery.Contains( index ) && checkedScenery.Add( index ) ) ) return "Already there";
		return null;
	}

	bool IsRemovable( int sceneryIndex )
	{
		var scenery = course.Preset.Scenery;
		return (uint)sceneryIndex < scenery.Count && scenery[sceneryIndex].Removable;
	}
}
