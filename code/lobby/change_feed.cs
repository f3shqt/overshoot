namespace Overshoot;

public sealed class ChangeFeed
{
	const int MaxWaitingChanges = 4096;

	readonly Dictionary<int, byte[]> waitingChanges = new();
	int latestKnownRevision;

	public int AppliedRevision { get; private set; }
	public bool NeedsSnapshot { get; private set; } = true;
	public bool IsBehind => NeedsSnapshot || latestKnownRevision > AppliedRevision && !waitingChanges.ContainsKey( AppliedRevision + 1 );

	public void Receive( int revision, byte[] change )
	{
		bool alreadyApplied = !NeedsSnapshot && revision <= AppliedRevision;
		if ( change == null || alreadyApplied ) return;
		if ( waitingChanges.Count >= MaxWaitingChanges )
		{
			waitingChanges.Clear();
			RequireSnapshot();
		}
		waitingChanges.TryAdd( revision, change );
		NoteHostRevision( revision );
	}

	public void NoteHostRevision( int revision ) => latestKnownRevision = Math.Max( latestKnownRevision, revision );

	public void ContinueFromSnapshot( int revision )
	{
		AppliedRevision = revision;
		NeedsSnapshot = false;
		foreach ( int outdated in waitingChanges.Keys.Where( waiting => waiting <= revision ).ToArray() ) waitingChanges.Remove( outdated );
	}

	public bool TryTakeNext( out byte[] change )
	{
		change = null;
		if ( NeedsSnapshot || !waitingChanges.Remove( AppliedRevision + 1, out change ) ) return false;
		AppliedRevision++;
		return true;
	}

	public void RequireSnapshot() => NeedsSnapshot = true;
}
