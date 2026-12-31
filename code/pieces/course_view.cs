namespace Overshoot;

public sealed class PieceTag : Component { public int Piece { get; set; } }

public sealed class CourseView : Component
{
	readonly record struct PlacedPiece( GameObject Object, PieceKind Kind );

	public static CourseView Current { get; private set; }
	public Course Course { get; private set; }

	readonly Dictionary<int, PlacedPiece> placed = new();
	readonly Dictionary<int, GameObject> outlines = new();
	readonly HashSet<int> highlighted = new();

	public void Setup( Course course )
	{
		Clear();
		Current = this;
		Course = course;
		if ( course == null ) return;
		PieceArt.Warm();
		foreach ( var piece in course.Pieces.Values ) AddOrMove( piece );
		course.Applied += Follow;
	}

	public GameObject ObjectOf( int id ) => placed.TryGetValue( id, out var piece ) && piece.Object.IsValid() ? piece.Object : null;

	public static int PieceOf( GameObject hit ) => hit.IsValid() ? hit.Components.GetInAncestorsOrSelf<PieceTag>()?.Piece ?? 0 : 0;

	public void Highlight( IEnumerable<int> ids )
	{
		var wanted = ids == null ? new HashSet<int>() : ids.ToHashSet();
		if ( wanted.SetEquals( highlighted ) ) return;
		foreach ( int id in highlighted )
			if ( !wanted.Contains( id ) ) RemoveOutline( id );
		highlighted.Clear();
		highlighted.UnionWith( wanted );
		foreach ( int id in highlighted ) AddOutline( id );
	}

	void Follow( Change change )
	{
		var addedIds = change.Added.Select( piece => piece.Id ).ToHashSet();
		foreach ( var piece in change.Removed )
			if ( !addedIds.Contains( piece.Id ) ) Remove( piece.Id );
		foreach ( var piece in change.Added ) AddOrMove( piece );
	}

	void AddOrMove( Piece piece )
	{
		// A moved part keeps its object, and with it the speaker and anything else that found it.
		if ( ObjectOf( piece.Id ) is { } existing && placed[piece.Id].Kind == piece.Kind )
		{
			existing.LocalTransform = piece.Pose;
			existing.Transform.ClearInterpolation();
			return;
		}
		Remove( piece.Id );
		placed[piece.Id] = new( PieceArt.Build( GameObject, piece ), piece.Kind );
		if ( highlighted.Contains( piece.Id ) ) AddOutline( piece.Id );
	}

	void Remove( int id )
	{
		RemoveOutline( id );
		if ( !placed.Remove( id, out var piece ) || !piece.Object.IsValid() ) return;
		// Destroy waits for the end of the frame. Disabling takes the collision away now.
		piece.Object.Enabled = false;
		piece.Object.Destroy();
	}

	void AddOutline( int id )
	{
		if ( outlines.ContainsKey( id ) || ObjectOf( id ) is not { } target ) return;
		var outline = PieceArt.Outline( target, placed[id].Kind, false );
		outline.Tint = PieceGhost.LineTint( GhostLook.Selected );
		outlines[id] = outline.GameObject;
	}

	void RemoveOutline( int id )
	{
		if ( outlines.Remove( id, out var outline ) && outline.IsValid() ) outline.Destroy();
	}

	void Clear()
	{
		if ( Course != null ) Course.Applied -= Follow;
		foreach ( int id in placed.Keys.ToArray() ) Remove( id );
		highlighted.Clear();
		Course = null;
	}

	protected override void OnDestroy()
	{
		Clear();
		if ( Current == this ) Current = null;
	}
}
