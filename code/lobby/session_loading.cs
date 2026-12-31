namespace Overshoot;

public sealed partial class Session
{
	const float BuildTimeoutSeconds = 30;
	// The loading screen has to be up before the heavy work.
	const int FramesBeforeBuild = 2;
	const int HostSlot = 0;

	Func<Course> createPendingCourse;
	int framesUntilBuild;
	bool waitingForLobby;
	TimeUntil connectionTimeout;
	GameObject scenery, authority;

	public void StartNew( string presetKey, bool online )
	{
		if ( !CanChooseWorld || Worlds.Find( presetKey ) is not { } preset ) return;
		BeginLoading( online, library.StartNew( preset.Name ), () => CreateNewCourse( preset ) );
	}

	public void Load( SavedWorld saved, bool online )
	{
		if ( !CanChooseWorld || saved == null ) return;
		if ( Worlds.Find( saved.Preset ) is not { } preset )
		{
			Status = "That world is not in this version.";
			return;
		}
		if ( library.OpenOrNull( saved ) is not { } opened )
		{
			library.Refresh();
			Status = "Could not read that world. Its files have been kept.";
			return;
		}
		BeginLoading( online, opened.Save, () => RestoreSavedCourse( opened, preset ) );
	}

	Course RestoreSavedCourse( OpenedSave save, WorldPreset preset )
	{
		var (course, droppedCount) = CourseRestorer.Restore( save.State, preset );
		if ( droppedCount == 1 ) Notify( "One part no longer fits and was left out" );
		else if ( droppedCount > 1 ) Notify( $"{droppedCount} parts no longer fit and were left out" );
		else if ( save.RecoveredFromDamage ) Notify( "Opened the last good save" );
		return course;
	}

	static Course CreateNewCourse( WorldPreset preset )
	{
		var course = new Course( preset );
		var starter = preset.StarterPieces( course.Ground ).ToArray();
		if ( starter.Length > 0 ) course.Apply( course.WithPermanentIds( new Change { Added = starter }, NoAuthor ) );
		return course;
	}

	void BeginLoading( bool online, WorldSave save, Func<Course> createCourse )
	{
		if ( Networking.IsConnecting )
		{
			Status = "Waiting for the current connection.";
			return;
		}
		Online = online || Networking.IsActive;
		Busy = true;
		WorldName = save.Name;
		worldSave = save;
		Status = "Building the world…";
		connectionTimeout = BuildTimeoutSeconds;
		framesUntilBuild = FramesBeforeBuild;
		createPendingCourse = createCourse;
	}

	void AdvanceLoading()
	{
		if ( createPendingCourse != null )
		{
			framesUntilBuild--;
			if ( framesUntilBuild <= 0 ) BuildPendingWorld();
			return;
		}
		if ( connectionTimeout )
		{
			DisconnectAndShowTitle( "Connection timed out. Check s&box and try again." );
			return;
		}
		if ( Networking.IsClient ) AdvanceJoining();
		else if ( waitingForLobby ) AdvanceWaitingForLobby();
		else if ( Online && FriendsLobby.IsClosed ) ShowTitle( "The lobby closed." );
		if ( !AtTitle && Local.IsValid() && Local.StockController.Body.IsValid() ) EnterPlay();
	}

	void BuildPendingWorld()
	{
		var createCourse = createPendingCourse;
		createPendingCourse = null;
		try
		{
			using var scope = Scene.Push();
			ClearWorld();
			AtTitle = false;
			CreatePlayableWorld( createCourse() );
			worldSave.StartTracking( Course );
			if ( Online ) StartLobby();
			else StartHosting();
		}
		catch ( Exception e )
		{
			Log.Warning( e );
			DisconnectAndShowTitle( "Could not build that world. Its save is unchanged." );
		}
	}

	void StartLobby()
	{
		Status = "Starting a friends lobby…";
		waitingForLobby = true;
		if ( !FriendsLobby.TryOpen() ) ShowTitle( "Could not start the lobby. Check your s&box connection." );
	}

	void AdvanceWaitingForLobby()
	{
		if ( !Networking.IsActive || !Networking.IsHost ) return;
		waitingForLobby = false;
		StartHosting();
	}

	void CreatePlayableWorld( Course course )
	{
		Camera.FieldOfView = PlayFieldOfView;
		CreateScenery( course, showroom: false );
	}

	void CreateTitleBackdrop( Course course ) => CreateScenery( course, showroom: true );

	void CreateScenery( Course course, bool showroom )
	{
		Course = course;
		scenery = Kit.Child( GameObject, "World", Vector3.Zero, Rotation.Identity );
		scenery.AddComponent<WorldView>().Setup( course, Camera, showroom );
		scenery.AddComponent<CourseView>().Setup( course );
	}

	void StartHosting()
	{
		using var scope = Scene.Push();
		authority = new GameObject( true, "Authority" ) { NetworkMode = NetworkMode.Never };
		Link = authority.AddComponent<Link>();
		Link.Preset = Course.Preset.Key;
		Link.World = WorldName;
		Link.Revision = Course.Revision;
		authority.AddComponent<RadioLink>();
		if ( Online && !FriendsLobby.TryShare( authority, null ) )
		{
			DisconnectAndShowTitle( "The lobby could not share this world. Please try again." );
			return;
		}
		TrySpawnRider( Connection.Local, HostSlot );
	}

	bool TrySpawnRider( Connection owner, int slot )
	{
		using var scope = Scene.Push();
		var riderObject = new GameObject( true, $"Rider {slot + 1}" ) { NetworkMode = NetworkMode.Never };
		riderObject.WorldPosition = SpawnSearch.Find( Course, slot, feet => StandingRoom.IsFreeOfRidersAndScenery( Scene, feet, Bodies() ) );
		riderObject.Tags.Add( "player" );
		var stockController = riderObject.AddComponent<PlayerController>();
		stockController.ThirdPerson = false;
		stockController.ToggleCameraModeButton = "";
		stockController.EyeAngles = new Angles( 0, Course.Preset.SpawnYaw, 0 );
		var rider = riderObject.AddComponent<Rider>();
		rider.Slot = slot;
		riderObject.AddComponent<RiderMovement>();
		riderObject.AddComponent<RiderRadio>();
		riderObject.AddComponent<RiderPresence>();
		if ( Online && !FriendsLobby.TryShare( riderObject, owner ) )
		{
			riderObject.Destroy();
			return false;
		}
		Bind( rider );
		return true;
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
		ShowLoadingNoticeForItsFullTime();
		if ( !Host ) return;
		worldSave.PostponeAutosave();
		if ( Online ) WelcomeConnectedGuests();
	}

	void ShowLoadingNoticeForItsFullTime() => sinceNotice = 0;

	void ClearWorld()
	{
		foreach ( var tool in Tools ) tool.Close();
		if ( Host && !AtTitle )
			for ( int slot = 0; slot < Capacity; slot++ )
				StopMusicFrom( slot );
		guests.Clear();
		changeFeed = null;
		chunkJoiner = null;
		// Disconnect ends the transport, but the scene and its networked roots stay.
		foreach ( var rider in Scene.GetAll<Rider>().ToArray() ) rider.GameObject.DestroyImmediate();
		foreach ( var link in Scene.GetAll<Link>().ToArray() ) link.GameObject.DestroyImmediate();
		if ( authority.IsValid() ) authority.DestroyImmediate();
		if ( scenery.IsValid() ) scenery.DestroyImmediate();
		authority = scenery = null;
		Local = null;
		Link = null;
		Course = null;
	}

	void StopMusicFrom( int slot )
	{
		if ( Link.IsValid() ) Link.GetComponent<RadioLink>()?.Forget( slot );
	}
}
