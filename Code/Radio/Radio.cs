namespace Overshoot;

/// <summary>A line of the list in the panel.</summary>
internal sealed record RadioRow( RadioTrack Track, string Owner, bool Private, bool Current );

/// <summary>Every boombox on this machine: the player's own music folder, the panel's commands and the speakers.
/// Only the player's own click shares titles, and only shared titles can be asked for by anyone else.</summary>
public sealed class Radio : Component
{
	public static Radio Current { get; private set; }
	public const string MusicFolder = "overshoot/music";
	const int MaxFiles = 5000;
	const float PanelReach = 280;
	/// <summary>A little more than the panel allows, because the host sees a rider late.</summary>
	internal const float HostReach = 360;
	// Set by the project's editor extension. Game clients without a file browser can still
	// copy the resolved local folder path to Explorer.
	public static Func<bool> OpenMusicDirectory { get; set; }

	public bool PanelOpen { get; private set; }
	/// <summary>Three times is enough to know the key.</summary>
	public string Hint => opens < 3 && CanOpen ? "E  Boombox" : "";
	/// <summary>Changes with everything the panel shows.</summary>
	public int Revision { get; private set; }
	public bool Sharing { get; private set; }
	public int Volume { get; private set; } = 35;

	string[] files = Array.Empty<string>();
	RadioManifest mine = new( 1, Array.Empty<string>() ), shared;
	RadioHost privateHost;
	/// <summary>Music only this player hears, and all music in a solo game.</summary>
	RadioHost Solo => privateHost ??= new( CabinetPoint, true );
	readonly RadioShelf shelf = new();
	readonly Dictionary<int, RadioDeck> lobbyDecks = new(), soloDecks = new();
	Course course;
	RadioLink lobby;
	string lobbySeen, people = "", message = "";
	int opens, focus, soloVersion = -1, filter = -1, wanted, sends, refreshes;
	bool shuffle;
	double messageUntil, nextSend, nextRefresh, nextPeople;
	float openedAt, closedAt;
	List<RadioRow> rows;

	Session Session => Session.Current;
	internal int Slot => Session?.Local?.Slot ?? -1;
	bool Ready => Session.IsValid() && !Session.AtTitle && Session.Local.IsValid() && Session.Course != null;
	bool CanOpen => Ready && Session.Control && !BuildView.Overhead && KindOf( Session.Local.AimPiece ) == PieceKind.Boombox;

	/// <summary>The lobby's music, or null in a solo game.</summary>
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

	static PieceKind? KindOf( int piece ) => Session.Current?.Course?.Find( piece )?.Kind;

	internal static Vector3? CabinetPoint( int piece )
	{
		var found = Session.Current?.Course?.Find( piece );
		return found is { Kind: PieceKind.Boombox } box ? box.Position : null;
	}

	/// <summary>Sound comes from the middle of the cabinet, wherever it is drawn right now.</summary>
	static Vector3? SpeakerPoint( int piece )
	{
		if ( Session.Current?.Course?.Find( piece ) is not { Kind: PieceKind.Boombox } box ) return null;
		var view = CourseView.Current;
		var body = view.IsValid() ? view.ObjectOf( piece ) : null;
		return body.IsValid() ? body.WorldPosition + body.WorldRotation.Up * 10 : box.Position + box.Rotation.Up * 10;
	}

	internal void Touch()
	{
		Revision++;
		rows = null;
	}

	internal void Say( string text )
	{
		message = text ?? "";
		messageUntil = RealTime.NowDouble + 7;
		Touch();
	}

	protected override void OnEnabled() => Current = this;

	protected override void OnDisabled()
	{
		Watch( null );
		Quiet();
		if ( Current == this ) Current = null;
	}

	/// <summary>Host only. A player left: stop their broadcasts and drop their track list.</summary>
	public void Forget( int slot ) => Lobby?.Forget( slot );

	// Panel

	public void ClosePanel()
	{
		// Session and this component both look at the keys. The press that opened the panel must not close it.
		if ( !PanelOpen || RealTime.Now - openedAt < .05f ) return;
		PanelOpen = false;
		closedAt = RealTime.Now;
	}

	void Keys()
	{
		bool use = Input.Pressed( "Use" );
		if ( PanelOpen )
		{
			var rider = Session.IsValid() ? Session.Local : null;
			if ( !Ready || !Session.Playing || BuildView.Overhead || !rider.IsValid() || SpeakerPoint( focus ) is not { } at || (at - rider.WorldPosition).Length > PanelReach )
			{
				openedAt = 0;
				ClosePanel();
			}
			else if ( use || Input.Pressed( "Palette" ) )
			{
				ClosePanel();
				if ( PanelOpen ) return;
				Input.Clear( "Use" );
				Input.Clear( "Palette" );
			}
			return;
		}
		if ( !use || !CanOpen || RealTime.Now - closedAt < .05f ) return;
		focus = Session.Local.AimPiece;
		message = "";
		PanelOpen = true;
		opens++;
		openedAt = RealTime.Now;
		Input.Clear( "Use" );
		Scan();
	}

	RadioState LobbyState => lobby.IsValid() ? lobby.State : RadioState.Empty;
	RadioGroup SoloGroup => Solo.At( focus );
	RadioGroup LobbyGroup => LobbyState.Groups.FirstOrDefault( g => g.Has( focus ) );
	/// <summary>What this player hears at the open boombox.</summary>
	internal RadioGroup Playing => SoloGroup ?? LobbyGroup;
	internal bool InLobby => lobby.IsValid();
	/// <summary>Playing for this player while the lobby hears something else, or nothing.</summary>
	internal bool OnlyMe => InLobby && SoloGroup != null;
	internal bool Shuffle => Playing?.Shuffle ?? shuffle;
	internal bool Opening => Playing is { } group && (SoloGroup != null ? soloDecks : lobbyDecks).GetValueOrDefault( group.Id )?.Loading == true;
	// While private music covers the lobby's group it has to stay on all of the same speakers.
	internal bool CanUnlink => Playing?.Cabinets.Length > 1 && (SoloGroup == null || LobbyGroup == null);
	static bool Room( RadioGroup[] groups ) => groups.Any( g => g.Cabinets.Length < RadioHost.SpeakerLimit );
	internal bool CanLink => Playing == null && (Room( LobbyState.Groups ) || Room( Solo.State.Groups ));
	internal bool CanOpenFolder => OpenMusicDirectory != null;
	bool Alone => !Riders.Any();
	/// <summary>Whose track is on. A player on their own knows.</summary>
	internal string From => Playing is not { } group || Alone ? "" : OnlyMe ? "Only you hear this" : group.Slot == Slot ? "From you" : $"From {NameOf( group.Slot )}";

	/// <summary>One short line, only for what changed or went wrong.</summary>
	internal string Status
	{
		get
		{
			if ( message != "" ) return message;
			if ( Opening ) return "Opening track…";
			if ( Playing != null ) return Playing.Note ?? "";
			var stopped = LobbyState.Notes.Concat( Solo.State.Notes ).LastOrDefault( n => n?.Cabinets?.Contains( focus ) == true );
			return stopped?.Text ?? "";
		}
	}

	string NameOf( int slot ) => Scene.GetAll<Rider>().FirstOrDefault( r => r.Slot == slot )?.DisplayName ?? "Player";

	IEnumerable<Rider> Riders => Scene.GetAll<Rider>().Where( r => r.Slot != Slot ).OrderBy( r => r.Slot );
	/// <summary>The filters only help once there is more than one library to look at.</summary>
	internal (int Slot, string Name)[] Sharers => Riders.Where( r => LobbyState.Shares.Any( s => s.Slot == r.Slot ) ).Select( r => (r.Slot, r.DisplayName) ).ToArray();
	internal bool CanShare => Sharing || InLobby && !Alone && files.Length > 0;
	/// <summary>-1 is everyone.</summary>
	internal int Filter => filter;
	internal void ShowOnly( int slot )
	{
		filter = slot;
		Touch();
	}

	bool Listed => Sharing && shared != null && LobbyState.Shares.Any( s => s.Slot == Slot && s.Revision == shared.Revision );

	internal List<RadioRow> Rows
	{
		get
		{
			if ( rows != null ) return rows;
			var now = Playing;
			bool onlyMe = SoloGroup != null, listed = Listed, alone = Alone;
			// Naming the owner on every line only helps when there are several.
			string you = Sharers.Length > 0 ? "You" : "";
			var all = new List<RadioRow>();
			if ( InLobby )
				foreach ( var track in Networking.IsClient ? shelf.Tracks : lobby.Host.Tracks )
					if ( track.Slot != Slot || listed )
						all.Add( new( track, track.Slot == Slot ? you : NameOf( track.Slot ), false, !onlyMe && now?.Track.Key == track.Key ) );
			for ( int i = listed ? shared.Titles.Length : 0; i < mine.Titles.Length; i++ )
			{
				var track = new RadioTrack( Slot, mine.Revision, i, mine.Titles[i] );
				all.Add( new( track, alone ? "" : "Only you hear this", true, onlyMe && now.Title == track.Title ) );
			}
			if ( filter >= 0 ) all.RemoveAll( r => r.Track.Slot != filter );
			all.Sort( ( a, b ) => RadioTrack.Compare( a.Track, b.Track ) );
			return rows = all;
		}
	}

	internal void Select( RadioRow row )
	{
		if ( row == null || !PanelOpen ) return;
		if ( row.Current ) { PlayPause(); return; }
		message = "";
		if ( !row.Private )
		{
			// Back to what everybody hears.
			if ( SoloGroup != null ) Private( RadioAction.Stop );
			Ask( RadioAction.Pick, row.Track );
			return;
		}
		Private( RadioAction.Pick, row.Track with { Slot = 0 } );
		// The lobby's group is silent for this player on all of its speakers, or the two would overlap.
		if ( LobbyGroup is { } group ) Solo.Cover( focus, group.Cabinets );
	}

	internal void PlayPause()
	{
		if ( Playing is { } group ) Act( group.Paused ? RadioAction.Play : RadioAction.Pause );
		else if ( Rows.Count > 0 ) Select( Rows[shuffle ? new Random().Next( Rows.Count ) : 0] );
	}

	internal void Skip() => Act( RadioAction.Skip );
	internal void Stop() => Act( RadioAction.Stop );

	internal void ToggleShuffle()
	{
		shuffle = !Shuffle;
		if ( Playing != null ) Act( shuffle ? RadioAction.ShuffleOn : RadioAction.ShuffleOff );
		Touch();
	}

	internal void LinkSpeakers()
	{
		if ( CanUnlink ) Act( RadioAction.Unlink );
		else if ( !CanLink ) return;
		else if ( Room( LobbyState.Groups ) ) Ask( RadioAction.Link, default );
		else Private( RadioAction.Link );
	}

	internal void SetVolume( int percent )
	{
		Volume = Math.Clamp( percent, 0, 100 );
		Touch();
	}

	void Act( RadioAction action )
	{
		if ( !PanelOpen ) return;
		message = "";
		if ( SoloGroup != null || !InLobby ) Private( action );
		else Ask( action, default );
	}

	void Private( RadioAction action, RadioTrack track = default )
	{
		if ( Solo.Control( action, focus, track, shuffle, RealTime.NowDouble ) is { } reason ) Say( reason );
		Touch();
	}

	void Ask( RadioAction action, RadioTrack track )
	{
		if ( !Ready || !lobby.IsValid() ) return;
		if ( Networking.IsClient ) Courier?.Ask( action, focus, track.Slot, track.Revision, track.Index, shuffle );
		else if ( lobby.Control( Session.Local, action, focus, track, shuffle ) is { } reason ) Say( reason );
	}

	RiderRadio Courier => Session.Local.GetComponent<RiderRadio>();

	// The player's own folder

	internal void Scan()
	{
		try
		{
			var data = FileSystem.Data;
			data.CreateDirectory( MusicFolder );
			var found = new List<string>();
			foreach ( var path in data.FindFile( MusicFolder, "*", false ) )
			{
				var name = path.Replace( '\\', '/' ).Split( '/' ).Last();
				if ( string.IsNullOrWhiteSpace( name ) || name.Contains( ':' ) || name.StartsWith( "." ) ||
					!RadioLimits.Listed( name ) || !data.FileExists( $"{MusicFolder}/{name}" ) ) continue;
				found.Add( name );
				if ( found.Count >= MaxFiles ) break;
			}
			found.Sort( StringComparer.OrdinalIgnoreCase );
			if ( !found.SequenceEqual( files ) )
			{
				files = found.ToArray();
				mine = new( mine.Revision + 1, RadioManifest.Name( files ) );
				Solo.Publish( 0, mine, RealTime.NowDouble );
				if ( Sharing ) Share();
			}
			Touch();
		}
		catch ( Exception ) { Say( "Couldn’t read the music folder." ); }
	}

	internal void Refresh()
	{
		int before = mine.Revision;
		message = "";
		Scan();
		// Anything new shows up in the list by itself.
		if ( message == "" && mine.Revision == before ) Say( files.Length == 0 ? "No music files found" : "No new tracks" );
	}

	internal void OpenFolder()
	{
		try
		{
			var data = FileSystem.Data;
			data.CreateDirectory( MusicFolder );
			if ( CanOpenFolder && OpenMusicDirectory() ) return;
			var path = data.GetFullPath( MusicFolder );
			if ( string.IsNullOrWhiteSpace( path ) ) { Say( "Couldn’t open the music folder." ); return; }
			Sandbox.UI.Clipboard.SetText( path );
			Say( "Path copied. Paste it into File Explorer." );
		}
		catch ( Exception ) { Say( "Couldn’t open the music folder." ); }
	}

	// Sharing

	/// <summary>The lobby gets titles and numbers. The file names stay here.</summary>
	void Share()
	{
		// Starting somewhere random keeps an old list apart from that of the next player in this slot.
		int revision = shared != null && shared.Revision < int.MaxValue ? shared.Revision + 1 : new Random().Next( 1, 1 << 30 );
		shared = new( revision, mine.Titles.Take( RadioManifest.MaxTracks ) );
	}

	internal void ToggleShare()
	{
		if ( Sharing ) { StopSharing(); return; }
		if ( !InLobby ) return;
		Scan();
		if ( mine.Titles.Length == 0 ) return;
		Sharing = true;
		Share();
		if ( mine.Titles.Length > RadioManifest.MaxTracks ) Say( $"Sharing your first {RadioManifest.MaxTracks} tracks" );
	}

	void StopSharing()
	{
		if ( !Sharing ) return;
		Sharing = false;
		Touch();
	}

	/// <summary>Which file is this track? Nothing outside the shared list has an answer.</summary>
	internal bool Resolve( bool local, RadioGroup group, out string file )
	{
		file = null;
		var list = local ? mine : Sharing ? shared : null;
		if ( list == null || list.Revision != group.Revision || (uint)group.Index >= (uint)list.Titles.Length || group.Index >= files.Length ) return false;
		file = files[group.Index];
		return true;
	}

	/// <summary>Keep the host's copy of our list right, with a limit on how often it is tried.</summary>
	void SyncShare( double now )
	{
		int want = Sharing ? shared.Revision : 0;
		int has = LobbyState.Shares.FirstOrDefault( s => s.Slot == Slot )?.Revision ?? 0;
		if ( want != wanted )
		{
			wanted = want;
			sends = 0;
			nextSend = want == 0 ? now : Math.Max( now, nextSend - 3 );
		}
		if ( want == has || now < nextSend ) return;
		if ( sends >= 8 )
		{
			if ( Sharing ) { StopSharing(); Say( "Couldn’t share your library. Try again." ); }
			return;
		}
		sends++;
		nextSend = now + 4;
		var data = Sharing ? shared.Encode() : Array.Empty<byte>();
		if ( Sharing ) shelf.Put( Slot, shared );
		if ( Networking.IsClient ) Courier?.Publish( data );
		else lobby.Publish( Slot, data );
	}

	internal void Shelve( int slot, RadioManifest list )
	{
		shelf.Put( slot, list );
		Touch();
	}

	/// <summary>Ask again for lists that never arrived. This is also how a late joiner gets them.</summary>
	void SyncShelf( double now )
	{
		if ( !Networking.IsClient ) return;
		if ( !shelf.Missing ) { refreshes = 0; nextRefresh = now + .5; return; }
		if ( now < nextRefresh || refreshes >= 8 ) return;
		refreshes++;
		nextRefresh = now + 3;
		Courier?.Refresh();
	}

	// Sound

	internal void Send( int group, int epoch, int number, byte[] block )
	{
		if ( Networking.IsClient ) Courier?.Send( group, epoch, number, block );
		else lobby?.Transmit( Slot, group, epoch, number, block );
	}

	internal void Receive( int group, int epoch, int number, byte[] block )
	{
		if ( lobbyDecks.TryGetValue( group, out var deck ) ) deck.Receive( epoch, number, block );
	}

	internal void Report( bool local, RadioGroup group, bool failed )
	{
		double now = RealTime.NowDouble;
		if ( !local && Networking.IsClient ) { Courier?.Report( group.Id, group.Epoch, failed ); return; }
		var host = local ? Solo : lobby.IsValid() ? lobby.Host : null;
		if ( failed ) host?.Failed( group.Slot, group.Id, group.Epoch, now );
		else host?.Finished( group.Slot, group.Id, group.Epoch, now );
	}

	/// <summary>The engine refused a voice. Stop instead of trying every frame.</summary>
	internal void Silence( RadioGroup group )
	{
		Solo.Control( RadioAction.Stop, group.Cabinets[0], default, false, RealTime.NowDouble );
		Say( "Speaker unavailable." );
	}

	internal static void Spatial( SoundHandle handle, Vector3 point )
	{
		handle.Position = point;
		handle.ListenLocal = false;
		handle.SpacialBlend = 1;
		handle.DistanceAttenuation = true;
		handle.FalloffMode = SoundFalloffMode.Physical;
		handle.MinDistance = 110;
		handle.Distance = 1350;
		handle.DopplerScale = 0;
	}

	void Watch( Course next )
	{
		if ( course == next ) return;
		if ( course != null ) course.Applied -= Applied;
		course = next;
		if ( course != null ) course.Applied += Applied;
		Quiet();
	}

	void Applied( Change change )
	{
		if ( !Ready ) return;
		foreach ( var piece in change.Added )
		{
			if ( piece.Kind != PieceKind.Boombox || change.Removed.Any( p => p.Id == piece.Id ) ) continue;
			var link = Lobby;
			var everybody = link == null ? Array.Empty<RadioGroup>() : link.State.Groups;
			float shared = RadioHost.Nearest( everybody, piece.Id, CabinetPoint, true ).Distance;
			float own = RadioHost.Nearest( Solo.State.Groups, piece.Id, CabinetPoint, true ).Distance;
			if ( link != null && !Networking.IsClient ) link.Host.Attach( piece.Id );
			// Beside this player's private music it carries that, for this player only.
			if ( own <= shared ) Solo.Attach( piece.Id );
		}
	}

	void Quiet()
	{
		foreach ( var deck in soloDecks.Values ) deck.Clear();
		soloDecks.Clear();
		Solo.Clear();
		Solo.Publish( 0, mine, RealTime.NowDouble );
		// Part numbers start again in another world.
		if ( !Networking.IsClient && Lobby is { } link ) link.Host.Clear();
		LeaveLobby();
	}

	void LeaveLobby()
	{
		foreach ( var deck in lobbyDecks.Values ) deck.Clear();
		lobbyDecks.Clear();
		shelf.Clear();
		lobby = null;
		lobbySeen = null;
		Sharing = false;
		shared = null;
		wanted = sends = refreshes = 0;
		Touch();
	}

	void Follow( Dictionary<int, RadioDeck> decks, RadioGroup[] groups, bool local )
	{
		foreach ( var deck in decks.Values ) deck.Synced = false;
		foreach ( var group in groups )
		{
			if ( !decks.TryGetValue( group.Id, out var deck ) ) decks[group.Id] = deck = new( this, local );
			deck.Synced = true;
			if ( deck.State != group ) deck.Apply( group );
		}
		foreach ( int id in decks.Where( d => !d.Value.Synced ).Select( d => d.Key ).ToArray() )
		{
			decks[id].Clear();
			decks.Remove( id );
		}
	}

	protected override void OnUpdate()
	{
		double now = RealTime.NowDouble;
		Watch( Ready ? Session.Course : null );
		Keys();
		if ( message != "" && now > messageUntil ) { message = ""; Touch(); }
		if ( !Ready ) return;

		var link = Lobby;
		if ( link != lobby )
		{
			LeaveLobby();
			lobby = link;
		}
		if ( InLobby )
		{
			SyncShare( now );
			if ( !Networking.IsClient ) lobby.Drive();
			if ( lobbySeen != lobby.Published )
			{
				lobbySeen = lobby.Published;
				shelf.Follow( lobby.State.Shares );
				Follow( lobbyDecks, lobby.State.Groups, false );
				Touch();
			}
			SyncShelf( now );
		}
		Solo.Tick( now );
		if ( soloVersion != Solo.Version )
		{
			soloVersion = Solo.Version;
			Follow( soloDecks, Solo.State.Groups, true );
			Touch();
		}
		if ( PanelOpen && now > nextPeople )
		{
			nextPeople = now + .5;
			var names = string.Join( '\n', Riders.Select( r => (r.Slot, r.DisplayName) ) );
			if ( names != people )
			{
				people = names;
				Touch();
			}
			var others = Sharers;
			if ( filter >= 0 && (others.Length == 0 || filter != Slot && others.All( f => f.Slot != filter )) ) ShowOnly( -1 );
		}

		foreach ( var deck in soloDecks.Values ) Play( deck, null );
		foreach ( var deck in lobbyDecks.Values ) Play( deck, soloDecks );
	}

	void Play( RadioDeck deck, Dictionary<int, RadioDeck> over )
	{
		var points = deck.Points;
		points.Clear();
		foreach ( int cabinet in deck.State.Cabinets )
		{
			if ( over != null && over.Values.Any( d => d.State.Has( cabinet ) ) ) continue;
			if ( SpeakerPoint( cabinet ) is { } point ) points.Add( point );
		}

		// Linked voices have correlated samples. Keep the level stable
		// when several cabinets are placed side by side.
		float weight = 0;
		if ( points.Count > 1 && Scene.Camera.IsValid() )
		{
			var listener = Scene.Camera.WorldPosition;
			foreach ( var speaker in points )
			{
				float distance = MathF.Sqrt( (speaker - listener).LengthSquared );
				if ( distance < 1350 ) weight += 110 / Math.Max( 110, distance );
			}
		}
		deck.Update( Volume * .01f / Math.Max( 1, weight ) );
	}
}
