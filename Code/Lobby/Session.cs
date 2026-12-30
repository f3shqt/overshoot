using Sandbox.Network;

namespace Overshoot;

/// <summary>One machine's view of a game: the title, loading, playing and the menu. The host also creates riders,
/// approves changes and saves. The course network code is in SessionCourse.cs.</summary>
public sealed partial class Session : Component, Component.INetworkListener
{
	public static Session Current { get; private set; }
	public const int Capacity = 4;
	const float AutosaveEvery = 90;

	public bool Host => !Networking.IsClient;
	public bool Online { get; private set; }
	public bool AtTitle { get; private set; } = true;
	public bool Busy { get; private set; }
	public bool MenuOpen { get; private set; }
	public bool Playing => !AtTitle && !Busy && !MenuOpen;
	/// <summary>The player has the keyboard and mouse: no menu, palette or boombox panel is open.</summary>
	public bool Control => Playing && Builder.Current?.PaletteOpen != true && Radio.Current?.PanelOpen != true;
	/// <summary>The course being played, or the one behind the title.</summary>
	public Course Course { get; private set; }
	public Rider Local { get; private set; }
	public CameraComponent Camera { get; internal set; }
	public Link Link { get; private set; }
	internal Menu Menu { get; set; }

	public string Notice { get; private set; } = "";
	/// <summary>Seconds since the notice appeared. The HUD fades it.</summary>
	public float NoticeAge => sinceNotice;
	/// <summary>One line for the menu.</summary>
	public string Status { get; private set; } = "";
	public string WorldName { get; private set; } = "";
	/// <summary>A friends lobby is being opened around a running solo world.</summary>
	public bool Opening { get; private set; }
	/// <summary>Leaving stopped because the world could not be saved. The menu then offers a choice.</summary>
	public bool SaveFailed { get; private set; }
	/// <summary>The most recent save did not work. Another try follows by itself.</summary>
	public bool SaveTrouble { get; private set; }
	/// <summary>A joined client never has a world folder, even in the moment after the lobby closed.</summary>
	public bool CanSave => Host && !AtTitle && !Busy && worldId.Length > 0;
	public bool CanInvite => Online && Host && !Busy && Networking.IsActive && PlayerCount < Capacity;
	/// <summary>The other people in this world.</summary>
	public IEnumerable<string> Friends => Scene.GetAll<Rider>().Where( r => r != Local ).OrderBy( r => r.Slot ).Select( r => r.DisplayName );
	public int PlayerCount => AtTitle ? 0 : !Online ? 1 : Host ? guests.Count + 1 : Scene.GetAll<Rider>().Count();
	/// <summary>Saved worlds, newest first. Read again whenever the title opens.</summary>
	public IReadOnlyList<Archive.Slot> Saves => saves;
	public Archive.Slot Latest => saves.FirstOrDefault( s => s.Usable && Worlds.Find( s.Preset ) != null );

	readonly Archive archive = new( new GameShelf() );
	readonly Game.Overlay overlay = new();
	List<Archive.Slot> saves = new();
	GameObject site, authority;
	Action build;
	int warm, savedRevision;
	string worldId = "";
	long created;
	bool hostPending, onDisk;
	TimeUntil autosave, timeout;
	TimeSince sinceNotice;
	bool wasOverhead;

	protected override void OnEnabled() => Current = this;

	protected override void OnStart()
	{
		LoadHints();
		if ( Networking.IsClient ) { Join(); return; }
		ShowTitle();
	}

	// ---- Title

	void RefreshSaves()
	{
		saves = new();
		if ( !Host ) return;
		try { saves = archive.List(); }
		catch ( Exception ) { Status = "Saved worlds are unavailable."; }
	}

	void ShowTitle( string message = "" )
	{
		using var scope = Scene.Push();
		ClearWorld();
		AtTitle = true;
		Online = MenuOpen = Busy = SaveFailed = SaveTrouble = hostPending = Opening = false;
		WorldName = worldId = Notice = "";
		Status = message;
		RefreshSaves();
		var preset = Worlds.Find( Latest?.Preset ?? "" ) ?? Worlds.All[0];
		CreateWorld( FreshCourse( preset ), true );
		Menu?.Opened();
	}

	public Archive.Slot Rename( Archive.Slot slot, string name ) => Keep( () => archive.Rename( slot.Id, name ) );
	public Archive.Slot Duplicate( Archive.Slot slot ) => Keep( () => archive.Duplicate( slot.Id ) );
	public void Delete( Archive.Slot slot ) => Keep( () => { archive.Delete( slot.Id ); return null; } );

	Archive.Slot Keep( Func<Archive.Slot> work )
	{
		if ( !AtTitle || Busy || !Host ) return null;
		Status = "";
		Archive.Slot result = null;
		string problem = "";
		try { result = work(); }
		catch ( Exception e ) { problem = e is SaveException ? $"{e.Message}." : "That did not work. Your files are unchanged."; }
		RefreshSaves();
		if ( problem.Length > 0 ) Status = problem;
		return result;
	}

	// ---- Starting

	public void StartNew( string presetKey, bool online )
	{
		if ( !AtTitle || Busy || !Host || Worlds.Find( presetKey ) is not { } preset ) return;
		var name = preset.Name;
		for ( int n = 2; saves.Any( s => s.Name == name ); n++ ) name = $"{preset.Name} {n}";
		Begin( online, name, Archive.NewId(), DateTime.UtcNow.Ticks, false, () => FreshCourse( preset ) );
	}

	public void Load( Archive.Slot slot, bool online )
	{
		if ( !AtTitle || Busy || !Host || slot == null ) return;
		if ( Worlds.Find( slot.Preset ) is not { } preset ) { Status = "That world is not in this version."; return; }
		CourseState state;
		WorldFile file;
		bool recovered;
		try
		{
			file = archive.Open( slot.Id, out recovered );
			state = CourseState.Decode( file?.Body );
		}
		catch ( Exception ) { file = null; state = null; recovered = false; }
		if ( state == null )
		{
			RefreshSaves();
			Status = "Could not read that world. Its files have been kept.";
			return;
		}
		Begin( online, file.Name, slot.Id, file.Created, true, () =>
		{
			var course = state.Build( preset, out int dropped );
			if ( dropped > 0 ) Notify( dropped == 1 ? "One part no longer fits and was left out" : $"{dropped} parts no longer fit and were left out" );
			else if ( recovered ) Notify( "Opened the last good save" );
			return course;
		} );
	}

	static Course FreshCourse( WorldPreset preset )
	{
		var course = new Course( preset );
		var starter = preset.Starter( course.Ground ).ToArray();
		if ( starter.Length > 0 ) course.Apply( course.Number( new Change { Added = starter }, -1 ) );
		return course;
	}

	void Begin( bool online, string name, string id, long made, bool saved, Func<Course> make )
	{
		if ( Networking.IsConnecting ) { Status = "Waiting for the current connection."; return; }
		Online = online || Networking.IsActive;
		Busy = true;
		WorldName = name;
		worldId = id;
		created = made;
		Status = "Building the world…";
		timeout = 30;
		// Two frames so that the loading screen is up before the heavy work.
		warm = 2;
		build = () =>
		{
			using var scope = Scene.Push();
			ClearWorld();
			AtTitle = false;
			CreateWorld( make(), false );
			// Autosave waits for a first change. Leaving saves a new world either way, as the button says.
			savedRevision = Course.Revision;
			onDisk = saved;
			if ( Online )
			{
				Status = "Starting a friends lobby…";
				hostPending = true;
				if ( !OpenLobby() ) ShowTitle( "Could not start the lobby. Check your s&box connection." );
			}
			else HostReady();
		};
	}

	bool OpenLobby()
	{
		if ( Networking.IsActive ) return true;
		try
		{
			// The platform can supply a launch cap that takes precedence over LobbyConfig.
			LaunchArguments.MaxPlayers = Capacity;
			Networking.CreateLobby( new LobbyConfig
			{
				MaxPlayers = Capacity,
				Privacy = LobbyPrivacy.FriendsOnly,
				Hidden = true,
				DestroyWhenHostLeaves = true,
				Name = "Overshoot"
			} );
			return true;
		}
		catch ( Exception ) { return false; }
	}

	/// <summary>The course and its local visuals. Networked objects come after this.</summary>
	void CreateWorld( Course course, bool showroom )
	{
		Course = course;
		site = Kit.Child( GameObject, "World", Vector3.Zero, Rotation.Identity );
		if ( !showroom ) Camera.FieldOfView = 80;
		site.AddComponent<WorldView>().Setup( course, Camera, showroom );
		site.AddComponent<CourseView>().Setup( course );
	}

	/// <summary>Host only, once the world stands and any lobby is running.</summary>
	void HostReady()
	{
		using var scope = Scene.Push();
		authority = new GameObject( true, "Authority" ) { NetworkMode = NetworkMode.Never };
		Link = authority.AddComponent<Link>();
		Link.Preset = Course.Preset.Key;
		Link.World = WorldName;
		Link.Revision = Course.Revision;
		authority.AddComponent<RadioLink>();
		if ( Online && !Share( authority, null ) )
		{
			Networking.Disconnect();
			if ( IsValid ) ShowTitle( "The lobby could not share this world. Please try again." );
			return;
		}
		Buggy.StartHost( this );
		Spawn( null, 0 );
	}

	static bool Share( GameObject go, Connection owner ) => go.Network.Active || go.NetworkSpawn( new NetworkSpawnOptions
	{
		StartEnabled = true, Owner = owner, OwnerTransfer = OwnerTransfer.Fixed, OrphanedMode = NetworkOrphaned.Destroy
	} );

	/// <param name="owner">Null for the host's own rider.</param>
	bool Spawn( Connection owner, int slot )
	{
		using var scope = Scene.Push();
		var go = new GameObject( true, $"Rider {slot + 1}" ) { NetworkMode = NetworkMode.Never };
		go.WorldPosition = SpawnPoint( slot );
		go.Tags.Add( "player" );
		var controller = go.AddComponent<PlayerController>();
		controller.ThirdPerson = false;
		controller.ToggleCameraModeButton = "";
		controller.EyeAngles = new Angles( 0, Course.Preset.SpawnYaw, 0 );
		var rider = go.AddComponent<Rider>();
		rider.Slot = slot;
		go.AddComponent<RiderMove>();
		go.AddComponent<RiderRadio>();
		go.AddComponent<RiderPresence>();
		if ( Online && !Share( go, owner ?? Connection.Local ) ) { go.Destroy(); return false; }
		Bind( rider );
		return true;
	}

	/// <summary>Host only. A free place to stand near a slot's own start. Works from the records, so it is right
	/// before the colliders exist.</summary>
	public Vector3 SpawnPoint( int slot )
	{
		var first = Course.Preset.SpawnFor( slot );
		var ground = Course.Ground;
		for ( int i = 0; i < 80; i++ )
		{
			// Rings of eight, further out each time.
			var foot = first + (i == 0 ? Vector3.Zero : Rotation.FromYaw( i * 45 ) * Vector3.Forward * (60 * ((i + 7) / 8)));
			if ( i > 0 && !ground.Solid( foot ) ) continue;
			if ( ground.Solid( foot ) )
			{
				float floor = ground.HeightAt( foot ) + 1;
				if ( i > 0 || floor > foot.z ) foot.z = floor;
			}
			if ( Free( foot ) ) return foot;
		}
		// Built solid all around. Stand on top of it.
		var column = new BBox( first + new Vector3( -20, -20, -200 ), first + new Vector3( 20, 20, 20000 ) );
		return first.WithZ( Course.Near( column ).Select( p => Course.BoundsOf( p.Id ).Maxs.z + 2 ).Append( first.z ).Max() );
	}

	bool Free( Vector3 foot )
	{
		var body = new BBox( foot + new Vector3( -20, -20, 1 ), foot + new Vector3( 20, 20, 76 ) );
		if ( Course.Near( body ).Any( p => !p.Info.Pad && Solids.Overlap( p, body ) ) ) return false;
		if ( Bodies().Any( b => Solids.Touch( b, body ) ) ) return false;
		// Trees and rocks only exist as colliders. Start above the feet so a slope does not count.
		var middle = foot + Vector3.Up * 48;
		var hit = Scene.Trace.Box( new Vector3( 36, 36, 54 ), middle, middle + Vector3.Up ).WithoutTags( "player", "trigger" ).Run();
		return !hit.Hit && !hit.StartedSolid;
	}

	internal void Bind( Rider rider )
	{
		if ( AtTitle || Course == null || !rider.IsValid() || rider.IsProxy || Local.IsValid() ) return;
		Local = rider;
	}

	void EnterPlay()
	{
		Busy = false;
		Status = "";
		autosave = AutosaveEvery;
		// Loading may have left a note. Give it its full time on screen.
		sinceNotice = 0;
		if ( !Online || !Host ) return;
		foreach ( var peer in Connection.All.Where( p => p.IsActive ).ToArray() ) Welcome( peer );
	}

	// ---- Every frame

	protected override void OnUpdate()
	{
		Cursor();
		WatchHints();
		if ( Busy && !Loading() ) return;
		if ( !AtTitle && Online && !Networking.IsActive && !Networking.IsConnecting )
		{
			bool lost = CanSave && !Checkpoint();
			ShowTitle( lost ? "The lobby closed and your last changes could not be saved." : "The lobby closed." );
			return;
		}
		if ( Opening ) FinishOpening();
		if ( !AtTitle )
		{
			PumpGuests();
			PumpCourse();
			if ( Host && autosave )
			{
				if ( Course.Revision != savedRevision && !Checkpoint() ) Notify( "Could not save. Trying again soon" );
				autosave = AutosaveEvery;
			}
		}
		Escape();
	}

	void Cursor()
	{
		// While overhead the editor owns the mouse. Hand it over once, visible, and then leave it alone.
		bool overhead = BuildView.Overhead && !MenuOpen && !Busy;
		if ( !overhead ) Mouse.Visibility = !Busy && (AtTitle || MenuOpen) ? MouseVisibility.Visible : MouseVisibility.Auto;
		else if ( !wasOverhead ) Mouse.Visibility = MouseVisibility.Visible;
		wasOverhead = overhead;
	}

	/// <summary>True on the frame that everything is in place.</summary>
	bool Loading()
	{
		if ( build != null )
		{
			if ( --warm > 0 ) return false;
			var work = build;
			build = null;
			try { work(); }
			catch ( Exception e )
			{
				Log.Warning( e );
				if ( Online ) Networking.Disconnect();
				if ( IsValid ) ShowTitle( "Could not build that world. Its save is unchanged." );
			}
			return false;
		}
		if ( timeout )
		{
			if ( Online ) Networking.Disconnect();
			if ( IsValid ) ShowTitle( "Connection timed out. Check s&box and try again." );
			return false;
		}
		if ( Networking.IsClient ) PumpJoin();
		else if ( Online && !hostPending && !Networking.IsActive && !Networking.IsConnecting ) { ShowTitle( "The lobby closed." ); return false; }
		else if ( hostPending && Networking.IsActive && Networking.IsHost )
		{
			hostPending = false;
			HostReady();
		}
		if ( AtTitle || !Local.IsValid() || !Local.Controller.Body.IsValid() ) return false;
		EnterPlay();
		return true;
	}

	void Escape()
	{
		if ( overlay.IsOpen || Busy ) return;
		if ( !Input.EscapePressed && !Input.Pressed( "Menu" ) ) return;
		// At the top level Escape belongs to the platform.
		if ( AtTitle && Menu?.AtHome != false ) return;
		Input.EscapePressed = false;
		if ( AtTitle || MenuOpen ) { Menu?.Back(); return; }
		if ( Builder.Current?.PaletteOpen == true ) { Builder.Current.ClosePalette(); return; }
		if ( Radio.Current?.PanelOpen == true ) { Radio.Current.ClosePanel(); return; }
		if ( Builder.Current?.Cancel() == true ) return;
		if ( BuildView.Overhead ) { OverheadEditor.Current?.Exit(); return; }
		OpenMenu();
	}

	public void Notify( string text )
	{
		Notice = text ?? "";
		sinceNotice = 0;
	}

	// ---- Menu

	public void OpenMenu()
	{
		if ( !Playing ) return;
		Builder.Current?.ClosePalette();
		Radio.Current?.ClosePanel();
		MenuOpen = true;
		SaveFailed = false;
		Status = "";
		Menu?.Opened();
	}

	public void Resume()
	{
		if ( !MenuOpen ) return;
		MenuOpen = SaveFailed = false;
		Status = "";
	}

	/// <summary>Back from the choice after a failed save.</summary>
	public void KeepPlaying() => SaveFailed = false;

	bool Checkpoint()
	{
		if ( !CanSave || Course == null ) return false;
		autosave = AutosaveEvery;
		try
		{
			archive.Save( worldId, WorldName, created, CourseState.Capture( Course ) );
			savedRevision = Course.Revision;
			onDisk = true;
			SaveTrouble = false;
			return true;
		}
		catch ( Exception e )
		{
			Log.Warning( $"Save failed: {e.Message}" );
			SaveTrouble = true;
			return false;
		}
	}

	/// <param name="unsaved">Only offered after saving failed.</param>
	public void Leave( bool unsaved = false )
	{
		if ( AtTitle || Busy ) return;
		if ( Host && (!onDisk || Course.Revision != savedRevision) && !(unsaved && SaveFailed) && !Checkpoint() )
		{
			SaveFailed = true;
			return;
		}
		// A joined client is running the host's copy of the game. s&box unloads it on the way back to the platform.
		if ( Online && !Host )
		{
			Game.ReturnToMenu();
			return;
		}
		if ( Online || Opening ) Networking.Disconnect();
		if ( IsValid ) ShowTitle();
	}

	public void OpenFriends()
	{
		try
		{
			Game.Overlay.ShowFriendsList( new Sandbox.Modals.FriendsListModalOptions() );
			Status = "";
		}
		catch ( Exception ) { Status = "Open the friends list from the s&box menu."; }
	}

	public void OpenSettings()
	{
		try { Game.Overlay.ShowSettingsModal(); }
		catch ( Exception ) { Status = "Open Settings from the s&box menu."; }
	}

	/// <summary>Turn a running solo world into a friends lobby. Nothing is rebuilt: the rider, the vehicles and the
	/// host object simply start being networked.</summary>
	public void OpenToFriends()
	{
		if ( Online || Opening || !Host || AtTitle || Busy ) return;
		if ( Networking.IsConnecting || !OpenLobby() ) { Status = "Could not start the lobby. Check your s&box connection."; return; }
		Opening = true;
		timeout = 25;
		Status = "";
	}

	void FinishOpening()
	{
		if ( Networking.IsActive && Networking.IsHost )
		{
			using var scope = Scene.Push();
			Opening = false;
			Online = true;
			if ( !Share( authority, null ) || !Local.IsValid() || !Share( Local.GameObject, Connection.Local ) )
			{
				// Better to save and start over than to sit in a lobby nobody can use.
				bool kept = Checkpoint();
				Networking.Disconnect();
				if ( IsValid ) ShowTitle( kept ? "The lobby could not share this world. It has been saved." : "The lobby could not share this world, and it could not be saved." );
				return;
			}
			// Also puts the vehicles that already stand here on the network.
			Buggy.StartHost( this );
			Notify( "Friends can join now" );
			foreach ( var peer in Connection.All.Where( p => p.IsActive ).ToArray() ) Welcome( peer );
			if ( MenuOpen ) OpenFriends();
		}
		else if ( timeout )
		{
			Opening = false;
			Networking.Disconnect();
			if ( MenuOpen ) Status = "Could not start the lobby. You are still playing solo.";
			else Notify( "Could not start the lobby" );
		}
	}

	// ---- Leaving

	void ClearWorld()
	{
		Builder.Current?.ClosePalette();
		// A selection, a line and a held piece may each need one step.
		for ( int i = 0; i < 8 && Builder.Current?.Cancel() == true; i++ ) { }
		Radio.Current?.ClosePanel();
		// Leave, not Exit: Exit first takes back a drop that is still being placed.
		OverheadEditor.Current?.Leave();
		BuildView.Reset();
		if ( Host && !AtTitle )
			for ( int slot = 0; slot < Capacity; slot++ )
			{
				Buggy.Forget( slot );
				Radio.Current?.Forget( slot );
			}
		guests.Clear();
		feed = null;
		parcel = null;
		// Disconnect ends the transport, but the scene and its networked roots stay.
		foreach ( var buggy in Scene.GetAll<Buggy>().ToArray() ) buggy.GameObject.DestroyImmediate();
		foreach ( var rider in Scene.GetAll<Rider>().ToArray() ) rider.GameObject.DestroyImmediate();
		foreach ( var link in Scene.GetAll<Link>().ToArray() ) link.GameObject.DestroyImmediate();
		if ( authority.IsValid() ) authority.DestroyImmediate();
		if ( site.IsValid() ) site.DestroyImmediate();
		authority = site = null;
		Local = null;
		Link = null;
		Course = null;
	}

	protected override void OnDisabled() => Mouse.Visibility = MouseVisibility.Auto;

	protected override void OnDestroy()
	{
		// The game was closed from the platform menu.
		if ( CanSave && Course != null && Course.Revision != savedRevision ) Checkpoint();
		if ( Current == this ) Current = null;
	}
}
