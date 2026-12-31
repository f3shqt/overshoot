namespace Overshoot;

public sealed partial class Session
{
	const float JoinTimeoutSeconds = 45, ChunkTimeoutSeconds = 30;
	const float RepeatRequestSeconds = 5;
	const float StuckSeconds = 1.5f;

	ChangeFeed changeFeed;
	WorldChunkJoiner chunkJoiner;
	RealTimeUntil nextJoinRequest, snapshotRequestDue;
	bool wasBehind;
	int previousAppliedRevision;

	void Join()
	{
		AtTitle = false;
		Busy = Online = true;
		Status = "Joining your friends…";
		connectionTimeout = JoinTimeoutSeconds;
		changeFeed = new();
		chunkJoiner = new();
		nextJoinRequest = 0;
	}

	void AdvanceJoining()
	{
		if ( !Link.IsValid() && !TryFindLink() ) return;
		if ( Course != null ) FollowHost();
		if ( !nextJoinRequest ) return;
		nextJoinRequest = RepeatRequestSeconds;
		if ( Course == null ) Link.RequestWorld();
		else Link.Arrived();
	}

	bool TryFindLink()
	{
		Link = Scene.GetAll<Link>().FirstOrDefault();
		if ( !Link.IsValid() ) return false;
		WorldName = Link.World;
		return true;
	}

	internal void ChunkReceived( WorldChunk chunk )
	{
		if ( chunkJoiner == null ) return;
		if ( Busy )
		{
			connectionTimeout = ChunkTimeoutSeconds;
			nextJoinRequest = RepeatRequestSeconds;
			Status = $"Loading the world…  {100 * (chunk.Index + 1) / Math.Max( 1, chunk.Count )}%";
		}
		if ( chunkJoiner.TryComplete( chunk, out var world ) ) ReceiveSnapshot( CourseState.DecodeOrNull( world ) );
	}

	void ReceiveSnapshot( CourseState snapshot )
	{
		var preset = snapshot == null ? null : Worlds.Find( snapshot.Preset );
		if ( preset == null )
		{
			if ( Course == null ) DisconnectAndShowTitle( "Your friend is playing a different version." );
			return;
		}
		bool overtakenByChanges = Course != null && snapshot.Revision < changeFeed.AppliedRevision;
		if ( overtakenByChanges ) return;
		using var scope = Scene.Push();
		var (course, droppedCount) = CourseRestorer.Restore( snapshot, preset );
		if ( droppedCount > 0 ) Notify( "Some parts could not be shown" );
		if ( Course == null ) StartFromSnapshot( course, snapshot );
		else CatchUpWithSnapshot( course, snapshot );
	}

	void StartFromSnapshot( Course course, CourseState snapshot )
	{
		CreatePlayableWorld( course );
		changeFeed.ContinueFromSnapshot( snapshot.Revision );
		nextJoinRequest = 0;
	}

	void CatchUpWithSnapshot( Course course, CourseState snapshot )
	{
		var change = CourseRestorer.ChangeBetween( Course, course );
		changeFeed.ContinueFromSnapshot( snapshot.Revision );
		if ( !change.IsEmpty ) Course.Apply( change );
		Course.Resume( snapshot.Revision, snapshot.NextId );
		if ( !change.IsEmpty ) Committed?.Invoke( change );
	}

	internal void CommitReceived( int revision, byte[] change ) => changeFeed?.Receive( revision, change );

	void FollowHost()
	{
		if ( Host || changeFeed == null || Course == null ) return;
		ApplyReceivedChanges();
		if ( Course == null ) return;
		// Without the host's own count, a lost final change would go unnoticed.
		if ( Link.IsValid() ) changeFeed.NoteHostRevision( Link.Revision );
		RequestSnapshotWhenStuck();
	}

	void ApplyReceivedChanges()
	{
		while ( Course != null && changeFeed.TryTakeNext( out var bytes ) )
		{
			if ( Change.DecodeOrNull( bytes ) is not { } change )
			{
				changeFeed.RequireSnapshot();
				return;
			}
			ApplyCommitted( change );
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
		if ( !behind || !snapshotRequestDue || !Link.IsValid() ) return;
		snapshotRequestDue = RepeatRequestSeconds;
		Link.RequestWorld();
	}
}
