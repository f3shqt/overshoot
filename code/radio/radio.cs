namespace Overshoot;

public sealed partial class Radio : Component
{
	public const string MusicFolder = "overshoot/music";
	const float SpeakerHeight = 10;
	const int PrivateSlot = 0;

	public static Radio Current { get; private set; }

	// Null in a game client, which has no file browser.
	public static Func<bool> OpenMusicDirectory { get; set; }

	readonly RadioFolder folder = new();
	readonly RadioSharing sharing = new();
	readonly RadioHost privateHost = new( CabinetPoint, true );
	readonly RadioDecks lobbyDecks = new( false ), privateDecks = new( true );
	readonly List<Vector3> audibleSpeakers = new();
	Course course;
	RadioLink lobby;
	string followedSnapshot;
	int followedPrivateVersion = -1;

	public bool Sharing => sharing.Active;

	internal int Slot => Session?.Local?.Slot ?? -1;

	Session Session => Session.Current;
	bool Ready => Session.IsValid() && !Session.AtTitle && Session.Local.IsValid() && Session.Course != null;
	RiderRadio Courier => Session.Local.GetComponent<RiderRadio>();
	RadioState LobbyState => lobby.IsValid() ? lobby.State : RadioState.Empty;

	internal static RadioLink Lobby
	{
		get
		{
			var session = Session.Current;
			if ( !session.IsValid() || !session.Online || !session.Link.IsValid() ) return null;
			var link = session.Link.GetComponent<RadioLink>();
			return link.IsValid() ? link : null;
		}
	}

	static Piece? FindBoombox( int piece ) => Session.Current?.Course?.Find( piece ) is { Kind: PieceKind.Boombox } box ? box : null;

	internal static Vector3? CabinetPoint( int piece ) => FindBoombox( piece )?.Position;

	static Vector3? SpeakerPoint( int piece )
	{
		if ( FindBoombox( piece ) is not { } box ) return null;
		var view = CourseView.Current;
		var drawn = view.IsValid() ? view.ObjectOf( piece ) : null;
		return drawn.IsValid() ? drawn.WorldPosition + drawn.WorldRotation.Up * SpeakerHeight : box.Position + box.Rotation.Up * SpeakerHeight;
	}

	protected override void OnEnabled() => Current = this;

	protected override void OnDisabled()
	{
		WatchCourse( null );
		StopAllMusic();
		if ( Current == this ) Current = null;
	}

	protected override void OnUpdate()
	{
		double now = RealTime.NowDouble;
		WatchCourse( Ready ? Session.Course : null );
		HandleKeys();
		ExpireMessage( now );
		if ( !Ready ) return;
		FollowLobby( now );
		FollowPrivateMusic( now );
		if ( PanelOpen ) FollowPeople( now );
		foreach ( var deck in privateDecks.All ) Play( deck, deck.State.Cabinets );
		foreach ( var deck in lobbyDecks.All ) Play( deck, deck.State.Cabinets.Where( c => !privateDecks.PlaysAt( c ) ) );
	}

	void WatchCourse( Course next )
	{
		if ( course == next ) return;
		if ( course != null ) course.Applied -= JoinNewBoomboxes;
		course = next;
		if ( course != null ) course.Applied += JoinNewBoomboxes;
		StopAllMusic();
	}

	void JoinNewBoomboxes( Change change )
	{
		if ( !Ready ) return;
		foreach ( var piece in change.Added )
		{
			bool onlyMoved = change.Removed.Any( p => p.Id == piece.Id );
			if ( piece.Kind == PieceKind.Boombox && !onlyMoved ) JoinNearestMusic( piece.Id );
		}
	}

	void JoinNearestMusic( int cabinet )
	{
		var link = Lobby;
		var lobbyGroups = link == null ? Array.Empty<RadioGroup>() : link.State.Groups;
		float lobbyDistance = RadioHost.DistanceSquaredToPlaying( lobbyGroups, cabinet, CabinetPoint );
		float privateDistance = RadioHost.DistanceSquaredToPlaying( privateHost.State.Groups, cabinet, CabinetPoint );
		if ( link != null && !Networking.IsClient ) link.Host.JoinNearestPlaying( cabinet );
		if ( privateDistance <= lobbyDistance ) privateHost.JoinNearestPlaying( cabinet );
	}

	void StopAllMusic()
	{
		privateDecks.Clear();
		privateHost.Clear();
		PublishPrivately();
		// Part numbers start again in another world.
		if ( !Networking.IsClient && Lobby is { } link ) link.Host.Clear();
		LeaveLobby();
	}

	void PublishPrivately() => privateHost.Publish( PrivateSlot, folder.Library, RealTime.NowDouble );

	void LeaveLobby()
	{
		lobbyDecks.Clear();
		sharing.LeaveLobby();
		lobby = null;
		followedSnapshot = null;
		MarkChanged();
	}

	void FollowLobby( double now )
	{
		var link = Lobby;
		if ( link != lobby )
		{
			LeaveLobby();
			lobby = link;
		}
		if ( !InLobby ) return;
		UploadTitles( now );
		if ( !Networking.IsClient ) lobby.UpdateAsHost();
		if ( followedSnapshot != lobby.Published )
		{
			followedSnapshot = lobby.Published;
			sharing.FollowShares( lobby.State.Shares );
			lobbyDecks.Follow( this, lobby.State.Groups );
			MarkChanged();
		}
		if ( Networking.IsClient && sharing.TryStartRefresh( now ) ) Courier?.Refresh();
	}

	void UploadTitles( double now )
	{
		sharing.ScheduleChangedUpload( now );
		if ( !sharing.IsUploadDue( LobbyState.Shares, Slot, now ) ) return;
		if ( !sharing.UploadsExhausted )
		{
			var titles = sharing.StartUpload( Slot, now );
			if ( Networking.IsClient ) Courier?.Publish( titles );
			else lobby.PublishOrWithdraw( Slot, titles );
		}
		else if ( Sharing )
		{
			StopSharing();
			ShowMessage( "Couldn’t share your library. Try again." );
		}
	}

	internal void ReceiveTitles( int slot, RadioManifest library )
	{
		sharing.ReceiveTitles( slot, library );
		MarkChanged();
	}

	public void Forget( int slot ) => Lobby?.Forget( slot );

	void FollowPrivateMusic( double now )
	{
		privateHost.Tick( now );
		if ( followedPrivateVersion == privateHost.Version ) return;
		followedPrivateVersion = privateHost.Version;
		privateDecks.Follow( this, privateHost.State.Groups );
		MarkChanged();
	}

	void Play( RadioDeck deck, IEnumerable<int> cabinets )
	{
		audibleSpeakers.Clear();
		foreach ( int cabinet in cabinets )
			if ( SpeakerPoint( cabinet ) is { } point ) audibleSpeakers.Add( point );
		deck.Update( audibleSpeakers, Volume * .01f / LoudnessOfLinkedSpeakers() );
	}

	float LoudnessOfLinkedSpeakers()
	{
		if ( audibleSpeakers.Count < 2 || !Scene.Camera.IsValid() ) return 1;
		return Math.Max( 1, RadioOutput.CombinedLoudness( audibleSpeakers, Scene.Camera.WorldPosition ) );
	}

	internal string FileOrNull( bool isPrivate, RadioGroup group )
	{
		var library = isPrivate ? folder.Library : sharing.Library;
		bool isListed = library?.Revision == group.Revision && library.HasIndex( group.Index );
		return isListed ? folder.FileAt( group.Index ) : null;
	}

	internal void Send( int group, int epoch, int sequence, byte[] block )
	{
		if ( Networking.IsClient ) Courier?.Send( group, epoch, sequence, block );
		else lobby?.Transmit( Slot, group, epoch, sequence, block );
	}

	internal void Receive( int group, int epoch, int sequence, byte[] block ) => lobbyDecks.ForGroup( group )?.Receive( epoch, sequence, block );

	internal void ReportEnd( bool isPrivate, RadioGroup group, bool failed )
	{
		if ( !isPrivate && Networking.IsClient )
		{
			Courier?.Report( group.Id, group.Epoch, failed );
			return;
		}
		var host = isPrivate ? privateHost : lobby.IsValid() ? lobby.Host : null;
		host?.ReportEnd( group.Slot, group.Id, group.Epoch, failed, RealTime.NowDouble );
	}

	internal void StopUnavailableSpeaker( RadioGroup group )
	{
		privateHost.ControlOrRefuse( new RadioRequest( RadioAction.Stop, group.Cabinets[0], default, false ), RealTime.NowDouble );
		ShowMessage( "Speaker unavailable." );
	}
}
