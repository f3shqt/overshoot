namespace Overshoot;

internal sealed record RadioRow( RadioTrack Track, string Owner, bool IsPrivate, bool IsCurrent );

public sealed partial class Radio
{
	const float PanelReach = 280;
	const float ToggleGapSeconds = .05f;
	const int OpensBeforeKeyIsKnown = 3;
	const double MessageSeconds = 7, PeopleCheckSeconds = .5;
	const string OnlyYouHearThis = "Only you hear this";

	int timesOpened, focusedCabinet;
	float openedAt, closedAt;
	bool shuffleNext;
	string message = "", knownPeople = "";
	double messageUntil, nextPeopleCheck;
	List<RadioRow> rows;

	public bool PanelOpen { get; private set; }
	public bool CapturesControl => PanelOpen;
	public string Hint => timesOpened < OpensBeforeKeyIsKnown && CanOpen ? "E  Boombox" : "";
	public int Revision { get; private set; }
	public int Volume { get; private set; } = 35;

	RadioGroup PrivateGroup => privateHost.At( focusedCabinet );
	RadioGroup LobbyGroup => LobbyState.Groups.FirstOrDefault( g => g.Has( focusedCabinet ) );
	IEnumerable<Rider> OtherRiders => Scene.GetAll<Rider>().Where( r => r.Slot != Slot ).OrderBy( r => r.Slot );
	bool InLobby => lobby.IsValid();
	bool Alone => !OtherRiders.Any();
	bool CanOpen => Ready && Session.Control && !Session.View.Overhead && FindBoombox( Session.Local.AimedPieceId ) != null;
	bool CanKeepOpen => Ready && Session.Playing && !Session.View.Overhead && SpeakerPoint( focusedCabinet ) is { } speaker &&
		(speaker - Session.Local.WorldPosition).Length <= PanelReach;

	internal RadioGroup Playing => PrivateGroup ?? LobbyGroup;
	internal bool Shuffle => Playing?.Shuffle ?? shuffleNext;
	// While private music covers the lobby's group it has to stay on all of the same speakers.
	internal bool CanUnlink => Playing?.Cabinets.Length > 1 && (PrivateGroup == null || LobbyGroup == null);
	internal bool CanLink => Playing == null && (AnyHasRoom( LobbyState.Groups ) || AnyHasRoom( privateHost.State.Groups ));
	internal bool CanOpenFolder => OpenMusicDirectory != null;
	internal bool CanShare => Sharing || InLobby && !Alone && !folder.IsEmpty;
	internal int? ShownSlot { get; private set; }
	internal (int Slot, string Name)[] Sharers =>
		OtherRiders.Where( r => LobbyState.Shares.Any( s => s.Slot == r.Slot ) ).Select( r => (r.Slot, r.DisplayName) ).ToArray();

	static bool AnyHasRoom( RadioGroup[] groups ) => groups.Any( g => g.HasRoom );

	internal string PickedBy
	{
		get
		{
			if ( Playing is not { } group || Alone ) return "";
			if ( InLobby && PrivateGroup != null ) return OnlyYouHearThis;
			return group.Slot == Slot ? "From you" : $"From {NameOf( group.Slot )}";
		}
	}

	internal string Status
	{
		get
		{
			if ( message != "" ) return message;
			if ( Playing is { } group ) return IsLoading( group ) ? "Opening track…" : group.Note ?? "";
			var stopped = LobbyState.Notes.Concat( privateHost.State.Notes ).LastOrDefault( n => n?.Cabinets?.Contains( focusedCabinet ) == true );
			return stopped?.Text ?? "";
		}
	}

	bool IsLoading( RadioGroup group ) => (PrivateGroup != null ? privateDecks : lobbyDecks).ForGroup( group.Id )?.Loading == true;

	string NameOf( int slot ) => Scene.GetAll<Rider>().FirstOrDefault( r => r.Slot == slot )?.DisplayName ?? "Player";

	internal List<RadioRow> Rows => rows ??= BuildRows();

	List<RadioRow> BuildRows()
	{
		RadioGroup privateGroup = PrivateGroup, lobbyGroup = LobbyGroup;
		bool othersShare = Sharers.Length > 0, ownIsListed = sharing.IsListedIn( LobbyState.Shares, Slot );
		int sharedCount = ownIsListed ? sharing.Library.Titles.Length : 0;
		string ownerOfPrivate = Alone ? "" : OnlyYouHearThis;
		string OwnerOf( RadioTrack track ) => track.Slot != Slot ? NameOf( track.Slot ) : othersShare ? "You" : "";

		var lobbyRows = LobbyTracks.Where( t => t.Slot != Slot || ownIsListed )
			.Select( t => new RadioRow( t, OwnerOf( t ), false, privateGroup == null && lobbyGroup?.Track.Key == t.Key ) );
		var privateRows = folder.Library.TracksOf( Slot ).Skip( sharedCount )
			.Select( t => new RadioRow( t, ownerOfPrivate, true, privateGroup?.Title == t.Title ) );
		var shown = lobbyRows.Concat( privateRows ).Where( r => ShownSlot == null || r.Track.Slot == ShownSlot ).ToList();
		shown.Sort( ( a, b ) => RadioTrack.Compare( a.Track, b.Track ) );
		return shown;
	}

	List<RadioTrack> LobbyTracks => !InLobby ? new() : Networking.IsClient ? sharing.LobbyTracks : lobby.Host.Tracks;

	internal void MarkChanged()
	{
		Revision++;
		rows = null;
	}

	internal void ShowMessage( string text )
	{
		message = text ?? "";
		messageUntil = RealTime.NowDouble + MessageSeconds;
		MarkChanged();
	}

	void ExpireMessage( double now )
	{
		if ( message == "" || now <= messageUntil ) return;
		message = "";
		MarkChanged();
	}

	void HandleKeys()
	{
		bool usePressed = Input.Pressed( "Use" );
		if ( !PanelOpen )
		{
			if ( usePressed && CanOpen && RealTime.Now - closedAt >= ToggleGapSeconds ) OpenPanel();
		}
		else if ( !CanKeepOpen ) ClosePanelNow();
		else if ( usePressed || Input.Pressed( "Palette" ) )
		{
			ClosePanel();
			if ( PanelOpen ) return;
			Input.Clear( "Use" );
			Input.Clear( "Palette" );
		}
	}

	void OpenPanel()
	{
		focusedCabinet = Session.Local.AimedPieceId;
		message = "";
		PanelOpen = true;
		timesOpened++;
		openedAt = RealTime.Now;
		Input.Clear( "Use" );
		ScanFolder();
	}

	public void ClosePanel()
	{
		// Session looks at the same keys. The press that opened the panel must not close it.
		bool justOpened = RealTime.Now - openedAt < ToggleGapSeconds;
		if ( PanelOpen && !justOpened ) ClosePanelNow();
	}

	public bool TryStepBack()
	{
		if ( !PanelOpen ) return false;
		ClosePanel();
		return true;
	}

	public void Close() => ClosePanel();

	void ClosePanelNow()
	{
		PanelOpen = false;
		closedAt = RealTime.Now;
	}

	void FollowPeople( double now )
	{
		if ( now <= nextPeopleCheck ) return;
		nextPeopleCheck = now + PeopleCheckSeconds;
		var people = string.Join( '\n', OtherRiders.Select( r => (r.Slot, r.DisplayName) ) );
		if ( people != knownPeople )
		{
			knownPeople = people;
			MarkChanged();
		}
		if ( ShownSlot is { } slot && !CanFilterBy( slot ) ) ShowEveryone();
	}

	bool CanFilterBy( int slot )
	{
		var sharers = Sharers;
		return sharers.Length > 0 && (slot == Slot || sharers.Any( s => s.Slot == slot ));
	}

	internal void ShowEveryone()
	{
		ShownSlot = null;
		MarkChanged();
	}

	internal void ShowOnly( int slot )
	{
		ShownSlot = slot;
		MarkChanged();
	}

	internal void Select( RadioRow row )
	{
		if ( row == null || !PanelOpen ) return;
		if ( row.IsCurrent )
		{
			PlayPause();
			return;
		}
		message = "";
		if ( row.IsPrivate ) PlayPrivately( row.Track );
		else
		{
			if ( PrivateGroup != null ) ControlPrivate( RadioAction.Stop );
			ControlLobby( RadioAction.Pick, row.Track );
		}
	}

	void PlayPrivately( RadioTrack track )
	{
		ControlPrivate( RadioAction.Pick, track with { Slot = PrivateSlot } );
		// The lobby's group is silent for this player on all of its speakers, or the two would overlap.
		if ( LobbyGroup is { } group ) privateHost.Cover( focusedCabinet, group.Cabinets );
	}

	internal void PlayPause()
	{
		if ( Playing is { } group ) ControlPlaying( group.Paused ? RadioAction.Play : RadioAction.Pause );
		else if ( Rows.Count > 0 ) Select( Rows[shuffleNext ? new Random().Next( Rows.Count ) : 0] );
	}

	internal void Skip() => ControlPlaying( RadioAction.Skip );
	internal void Stop() => ControlPlaying( RadioAction.Stop );

	internal void ToggleShuffle()
	{
		shuffleNext = !Shuffle;
		if ( Playing != null ) ControlPlaying( shuffleNext ? RadioAction.ShuffleOn : RadioAction.ShuffleOff );
		MarkChanged();
	}

	internal void LinkOrUnlink()
	{
		if ( CanUnlink ) ControlPlaying( RadioAction.Unlink );
		else if ( !CanLink ) return;
		else if ( AnyHasRoom( LobbyState.Groups ) ) ControlLobby( RadioAction.Link );
		else ControlPrivate( RadioAction.Link );
	}

	internal void SetVolume( int percent )
	{
		Volume = Math.Clamp( percent, 0, 100 );
		MarkChanged();
	}

	void ControlPlaying( RadioAction action )
	{
		if ( !PanelOpen ) return;
		message = "";
		if ( PrivateGroup != null || !InLobby ) ControlPrivate( action );
		else ControlLobby( action );
	}

	RadioRequest RequestFor( RadioAction action, RadioTrack track ) => new( action, focusedCabinet, track, shuffleNext );

	void ControlPrivate( RadioAction action, RadioTrack track = default )
	{
		if ( privateHost.ControlOrRefuse( RequestFor( action, track ), RealTime.NowDouble ) is { } refusal ) ShowMessage( refusal );
		MarkChanged();
	}

	void ControlLobby( RadioAction action, RadioTrack track = default )
	{
		if ( !Ready || !InLobby ) return;
		if ( Networking.IsClient ) Courier?.Ask( action, focusedCabinet, track.Slot, track.Revision, track.Index, shuffleNext );
		else if ( lobby.ControlOrRefuse( Session.Local, RequestFor( action, track ) ) is { } refusal ) ShowMessage( refusal );
	}

	void ScanFolder()
	{
		try
		{
			var before = folder.Library;
			folder.Scan();
			if ( folder.Library != before )
			{
				PublishPrivately();
				if ( Sharing ) sharing.Share( folder.Library.Titles );
			}
			MarkChanged();
		}
		catch ( Exception ) { ShowMessage( "Couldn’t read the music folder." ); }
	}

	internal void Refresh()
	{
		var before = folder.Library;
		message = "";
		ScanFolder();
		bool nothingNew = message == "" && folder.Library == before;
		if ( nothingNew ) ShowMessage( folder.IsEmpty ? "No music files found" : "No new tracks" );
	}

	internal void OpenFolder()
	{
		try
		{
			folder.Create();
			if ( CanOpenFolder && OpenMusicDirectory() ) return;
			var path = folder.FullPath;
			if ( !string.IsNullOrWhiteSpace( path ) )
			{
				Sandbox.UI.Clipboard.SetText( path );
				ShowMessage( "Path copied. Paste it into File Explorer." );
				return;
			}
		}
		catch ( Exception ) { }
		ShowMessage( "Couldn’t open the music folder." );
	}

	internal void ToggleShare()
	{
		if ( Sharing )
		{
			StopSharing();
			return;
		}
		if ( !InLobby ) return;
		ScanFolder();
		if ( folder.IsEmpty ) return;
		sharing.Share( folder.Library.Titles );
		if ( folder.Library.Titles.Length > RadioManifest.MaxTracks ) ShowMessage( $"Sharing your first {RadioManifest.MaxTracks} tracks" );
	}

	void StopSharing()
	{
		sharing.Stop();
		MarkChanged();
	}
}
