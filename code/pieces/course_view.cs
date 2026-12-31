namespace Overshoot;

/// <summary>Sits on the root of every placed part and names its record.</summary>
public sealed class PieceTag : Component
{
	public int Piece { get; set; }
	public ModelRenderer Body { get; set; }
}

/// <summary>Keeps one local object per record and follows <see cref="Course.Applied"/>. It does no work between edits.</summary>
public sealed class CourseView : Component
{
	public static CourseView Current { get; private set; }
	public Course Course { get; private set; }
	/// <summary>Every part exists and is solid. Setup builds the whole course before it returns, so nobody can fall through.</summary>
	public bool Ready { get; private set; }

	readonly Dictionary<int, GameObject> objects = new();
	readonly Dictionary<int, PieceInfo> infos = new();
	readonly Dictionary<int, GameObject> marks = new();
	readonly HashSet<int> chosen = new();
	GhostLook look;

	public void Setup( Course course )
	{
		Clear();
		Current = this;
		Course = course;
		if ( course == null ) return;
		PieceArt.Warm();
		foreach ( var piece in course.Pieces.Values ) Put( piece );
		course.Applied += Follow;
		Ready = true;
	}

	public GameObject ObjectOf( int id ) => objects.TryGetValue( id, out var go ) && go.IsValid() ? go : null;

	/// <summary>The record a trace hit belongs to, or 0.</summary>
	public static int PieceOf( GameObject hit ) => hit.IsValid() ? hit.Components.GetInAncestorsOrSelf<PieceTag>()?.Piece ?? 0 : 0;

	/// <summary>Outline exactly these parts. The set is remembered, so a part that moves keeps its outline.</summary>
	public void Highlight( IEnumerable<int> ids, GhostLook look = GhostLook.Selected )
	{
		var next = ids == null ? new HashSet<int>() : ids.ToHashSet();
		if ( next.SetEquals( chosen ) && look == this.look ) return;
		if ( look != this.look )
			foreach ( int id in chosen ) Unmark( id );
		this.look = look;
		foreach ( int id in chosen )
			if ( !next.Contains( id ) ) Unmark( id );
		chosen.Clear();
		chosen.UnionWith( next );
		foreach ( int id in chosen ) Mark( id );
	}

	/// <summary>Draw parts another way than the course has them, until someone changes them or they are shown again.</summary>
	public void Show( IEnumerable<Piece> pieces )
	{
		foreach ( var piece in pieces )
			if ( objects.ContainsKey( piece.Id ) ) Put( piece );
	}

	void Follow( Change change )
	{
		var stays = change.Added.Select( p => p.Id ).ToHashSet();
		foreach ( var piece in change.Removed )
			if ( !stays.Contains( piece.Id ) ) Drop( piece.Id );
		foreach ( var piece in change.Added ) Put( piece );
	}

	void Put( Piece piece )
	{
		// A moved part keeps its object, and with it the speaker and anything else that found it. Static
		// colliders take the new pose at once.
		if ( objects.TryGetValue( piece.Id, out var go ) && go.IsValid() && infos[piece.Id] == piece.Info )
		{
			go.LocalTransform = piece.Pose;
			go.Transform.ClearInterpolation();
			return;
		}
		Drop( piece.Id );
		objects[piece.Id] = PieceArt.Build( GameObject, piece );
		infos[piece.Id] = piece.Info;
		if ( chosen.Contains( piece.Id ) ) Mark( piece.Id );
	}

	void Drop( int id )
	{
		Unmark( id );
		infos.Remove( id );
		if ( !objects.Remove( id, out var go ) || !go.IsValid() ) return;
		// Destroy waits for the end of the frame. Disabling takes the collision away now.
		go.Enabled = false;
		go.Destroy();
	}

	void Mark( int id )
	{
		if ( marks.ContainsKey( id ) || ObjectOf( id ) is not { } go ) return;
		var draw = PieceArt.Outline( go, infos[id], false );
		draw.Tint = PieceGhost.Lines( look );
		marks[id] = draw.GameObject;
	}

	void Unmark( int id )
	{
		if ( marks.Remove( id, out var mark ) && mark.IsValid() ) mark.Destroy();
	}

	void Clear()
	{
		if ( Course != null ) Course.Applied -= Follow;
		foreach ( int id in objects.Keys.ToArray() ) Drop( id );
		chosen.Clear();
		Course = null;
		Ready = false;
	}

	protected override void OnDestroy()
	{
		Clear();
		if ( Current == this ) Current = null;
	}
}
