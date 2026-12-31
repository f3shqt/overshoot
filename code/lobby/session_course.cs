namespace Overshoot;

public sealed partial class Session
{
	const int NoAuthor = -1;

	public event Action<Change> Committed;

	public IEnumerable<BBox> Bodies() => BodiesOf( Scene.GetAll<Rider>() );
	public IEnumerable<BBox> FriendBodies() => BodiesOf( Scene.GetAll<Rider>().Where( rider => rider != Local ) );

	static IEnumerable<BBox> BodiesOf( IEnumerable<Rider> riders ) =>
		riders.Where( rider => rider.StockController.IsValid() ).Select( rider => rider.Body );

	public void Submit( Change change )
	{
		if ( AtTitle || Busy || Course == null || change == null || change.IsEmpty ) return;
		if ( Host ) CommitOwnChange( change );
		else if ( Link.IsValid() ) RequestChange( change );
	}

	void CommitOwnChange( Change change )
	{
		int author = Local.IsValid() ? Local.Slot : HostSlot;
		if ( CommitOrExplain( change, author ) is { } problem ) Notify( problem );
	}

	void RequestChange( Change change )
	{
		var bytes = change.Encode();
		if ( bytes.Length > Link.MaxRequestBytes ) Notify( "Too many pieces at once" );
		else Link.Request( bytes );
	}

	internal string CommitOrExplain( Change request, int author )
	{
		bool undecodable = request.HiddenScenery.Length > Change.MaxScenery || request.ShownScenery.Length > Change.MaxScenery;
		if ( undecodable ) return "Too many rocks at once";
		if ( Course.FindProblem( request, Bodies().ToArray() ) is { } problem ) return problem;
		var change = Course.WithPermanentIds( request, author );
		// Send before applying. A listener may submit another change, which must go out after this one.
		Broadcast( change, Course.Revision + 1 );
		ApplyCommitted( change );
		return null;
	}

	void Broadcast( Change change, int revision )
	{
		if ( !Link.IsValid() ) return;
		Link.Revision = revision;
		if ( Online ) Link.Commit( revision, change.Encode() );
	}

	internal void ApplyCommitted( Change change )
	{
		Course.Apply( change );
		Committed?.Invoke( change );
	}

	internal void CatchUp( Change missed, int revision, int nextId )
	{
		if ( !missed.IsEmpty ) Course.Apply( missed );
		Course.Resume( revision, nextId );
		if ( !missed.IsEmpty ) Committed?.Invoke( missed );
	}
}
