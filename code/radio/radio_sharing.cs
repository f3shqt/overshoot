namespace Overshoot;

internal sealed class RadioSharing
{
	const double UploadRetrySeconds = 4, ChangedUploadSeconds = 1, RefreshRetrySeconds = 3, FirstRefreshSeconds = .5;
	const int NothingShared = 0;

	readonly RadioShelf shelf = new();
	readonly RetrySchedule uploads = new( UploadRetrySeconds ), refreshes = new( RefreshRetrySeconds );
	RadioManifest latest;
	int scheduledRevision;

	internal bool Active { get; private set; }
	internal RadioManifest Library => Active ? latest : null;
	internal List<RadioTrack> LobbyTracks => shelf.Tracks;
	internal bool UploadsExhausted => uploads.IsExhausted;

	int Revision => Library?.Revision ?? NothingShared;

	internal void Share( string[] titles )
	{
		latest = new( NextRevision(), titles.Take( RadioManifest.MaxTracks ) );
		Active = true;
	}

	int NextRevision()
	{
		if ( latest != null && latest.Revision < int.MaxValue ) return latest.Revision + 1;
		// A random start keeps this library apart from that of the next player in the same slot.
		return new Random().Next( 1, 1 << 30 );
	}

	internal void Stop() => Active = false;

	internal void LeaveLobby()
	{
		Stop();
		latest = null;
		shelf.Clear();
		scheduledRevision = NothingShared;
		uploads.ForgetAttempts();
		refreshes.ForgetAttempts();
	}

	internal bool IsListedIn( RadioShare[] shares, int slot ) => Active && HostRevision( shares, slot ) == Revision;

	static int HostRevision( RadioShare[] shares, int slot ) => shares.FirstOrDefault( s => s.Slot == slot )?.Revision ?? NothingShared;

	internal void ScheduleChangedUpload( double now )
	{
		if ( Revision == scheduledRevision ) return;
		scheduledRevision = Revision;
		double soonestChange = uploads.NextAt - (UploadRetrySeconds - ChangedUploadSeconds);
		uploads.RestartAt( Active ? Math.Max( now, soonestChange ) : now );
	}

	internal bool IsUploadDue( RadioShare[] shares, int slot, double now ) =>
		HostRevision( shares, slot ) != Revision && !uploads.IsWaiting( now );

	internal byte[] StartUpload( int slot, double now )
	{
		uploads.CountAttempt( now );
		if ( !Active ) return Array.Empty<byte>();
		shelf.Put( slot, latest );
		return latest.Encode();
	}

	internal void ReceiveTitles( int slot, RadioManifest library ) => shelf.Put( slot, library );

	internal void FollowShares( RadioShare[] shares ) => shelf.Follow( shares );

	internal bool TryStartRefresh( double now )
	{
		if ( !shelf.IsIncomplete )
		{
			refreshes.RestartAt( now + FirstRefreshSeconds );
			return false;
		}
		if ( refreshes.IsWaiting( now ) || refreshes.IsExhausted ) return false;
		refreshes.CountAttempt( now );
		return true;
	}
}
