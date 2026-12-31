namespace Overshoot;

internal sealed class JoinedWorld( Session session )
{
	const float RepeatRequestSeconds = 5;
	const float StuckSeconds = 1.5f;

	readonly ChangeFeed changeFeed = new();
	readonly WorldChunkJoiner chunkJoiner = new();
	RealTimeUntil nextJoinRequest = 0, snapshotRequestDue;
	bool wasBehind;
	int previousAppliedRevision;

	bool HasWorld => session.Course != null;

	public void AdvanceJoining()
	{
		FollowHost();
		if ( !nextJoinRequest ) return;
		nextJoinRequest = RepeatRequestSeconds;
		if ( HasWorld ) session.Link.Arrived();
		else session.Link.RequestWorld();
	}

	public void ChunkReceived( WorldChunk chunk )
	{
		if ( session.Busy )
		{
			nextJoinRequest = RepeatRequestSeconds;
			session.ShowDownloadProgress( chunk );
		}
		if ( chunkJoiner.TryComplete( chunk, out var world ) ) ReceiveSnapshot( CourseState.DecodeOrNull( world ) );
	}

	void ReceiveSnapshot( CourseState snapshot )
	{
		var preset = snapshot == null ? null : Worlds.Find( snapshot.Preset );
		if ( preset == null )
		{
			if ( !HasWorld ) session.DisconnectAndShowTitle( "Your friend is playing a different version." );
			return;
		}
		bool overtakenByChanges = HasWorld && snapshot.Revision < changeFeed.AppliedRevision;
		if ( overtakenByChanges ) return;
		using var scope = session.Scene.Push();
		var (course, droppedCount) = CourseRestorer.Restore( snapshot, preset );
		if ( droppedCount > 0 ) session.Notify( "Some parts could not be shown" );
		if ( HasWorld ) CatchUpWith( course, snapshot );
		else StartFrom( course, snapshot );
	}

	void StartFrom( Course course, CourseState snapshot )
	{
		session.CreatePlayableWorld( course );
		changeFeed.ContinueFromSnapshot( snapshot.Revision );
		nextJoinRequest = 0;
	}

	void CatchUpWith( Course course, CourseState snapshot )
	{
		var change = CourseRestorer.ChangeBetween( session.Course, course );
		changeFeed.ContinueFromSnapshot( snapshot.Revision );
		session.CatchUp( change, snapshot.Revision, snapshot.NextId );
	}

	public void CommitReceived( int revision, byte[] change ) => changeFeed.Receive( revision, change );

	public void FollowHost()
	{
		if ( session.Host || !HasWorld ) return;
		ApplyReceivedChanges();
		if ( !HasWorld ) return;
		// Without the host's own count, a lost final change would go unnoticed.
		if ( session.Link.IsValid() ) changeFeed.NoteHostRevision( session.Link.Revision );
		RequestSnapshotWhenStuck();
	}

	void ApplyReceivedChanges()
	{
		while ( HasWorld && changeFeed.TryTakeNext( out var bytes ) )
		{
			if ( Change.DecodeOrNull( bytes ) is not { } change )
			{
				changeFeed.RequireSnapshot();
				return;
			}
			session.ApplyCommitted( change );
		}
	}

	void RequestSnapshotWhenStuck()
	{
		bool behind = changeFeed.IsBehind;
		bool movedOn = previousAppliedRevision != changeFeed.AppliedRevision;
		// The host's count can arrive before the change itself, so only a feed that stands still has lost something.
		if ( behind && (!wasBehind || movedOn) ) snapshotRequestDue = StuckSeconds;
		wasBehind = behind;
		previousAppliedRevision = changeFeed.AppliedRevision;
		if ( !behind || !snapshotRequestDue || !session.Link.IsValid() ) return;
		snapshotRequestDue = RepeatRequestSeconds;
		session.Link.RequestWorld();
	}
}
