namespace Overshoot;

public sealed partial class Session
{
	const float OpeningTimeoutSeconds = 25;

	WorldSave worldSave = WorldSave.None;

	public bool Opening { get; private set; }
	public bool LeaveBlockedByFailedSave { get; private set; }
	public bool LastSaveFailed { get; private set; }
	public bool CanInvite => Online && Host && !Busy && Networking.IsActive && PlayerCount < Capacity;

	bool CanSave => Host && !AtTitle && !Busy && worldSave.HasFolder;

	public void OpenMenu()
	{
		if ( !Playing ) return;
		Builder.Current?.ClosePalette();
		Radio.Current?.ClosePanel();
		MenuOpen = true;
		LeaveBlockedByFailedSave = false;
		Status = "";
		Menu?.Opened();
	}

	public void Resume()
	{
		if ( !MenuOpen ) return;
		MenuOpen = LeaveBlockedByFailedSave = false;
		Status = "";
	}

	public void KeepPlaying() => LeaveBlockedByFailedSave = false;

	public void Leave()
	{
		if ( AtTitle || Busy ) return;
		if ( Host && !worldSave.IsUpToDate( Course ) && !TrySave() ) LeaveBlockedByFailedSave = true;
		else LeaveAsIs();
	}

	public void LeaveWithoutSaving()
	{
		if ( AtTitle || Busy || !LeaveBlockedByFailedSave ) return;
		LeaveAsIs();
	}

	void LeaveAsIs()
	{
		if ( Online && !Host ) LeaveHostsGame();
		else DisconnectAndShowTitle();
	}

	// A joined client is running the host's copy of the game. s&box unloads it on the way back to the platform.
	static void LeaveHostsGame() => Game.ReturnToMenu();

	void AutosaveWhenDue()
	{
		if ( !Host || !nextAutosave ) return;
		if ( worldSave.HasNewChanges( Course ) && !TrySave() ) Notify( "Could not save. Trying again soon" );
		nextAutosave = AutosaveSeconds;
	}

	bool TrySave()
	{
		if ( !CanSave || Course == null ) return false;
		nextAutosave = AutosaveSeconds;
		try
		{
			worldSave.Write( Course );
			LastSaveFailed = false;
			return true;
		}
		catch ( Exception e )
		{
			Log.Warning( $"Save failed: {e.Message}" );
			LastSaveFailed = true;
			return false;
		}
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

	public void OpenToFriends()
	{
		if ( Online || Opening || !Host || AtTitle || Busy ) return;
		if ( Networking.IsConnecting || !FriendsLobby.TryOpen() )
		{
			Status = "Could not start the lobby. Check your s&box connection.";
			return;
		}
		Opening = true;
		connectionTimeout = OpeningTimeoutSeconds;
		Status = "";
	}

	void AdvanceOpeningToFriends()
	{
		if ( Networking.IsActive && Networking.IsHost ) ShareRunningWorld();
		else if ( connectionTimeout ) GiveUpOpening();
	}

	void ShareRunningWorld()
	{
		using var scope = Scene.Push();
		Opening = false;
		Online = true;
		bool shared = FriendsLobby.TryShare( authority, null ) && Local.IsValid() && FriendsLobby.TryShare( Local.GameObject, Connection.Local );
		if ( !shared )
		{
			SaveAndLeaveUnusableLobby();
			return;
		}
		Notify( "Friends can join now" );
		WelcomeConnectedGuests();
		if ( MenuOpen ) OpenFriends();
	}

	void SaveAndLeaveUnusableLobby()
	{
		bool saved = TrySave();
		DisconnectAndShowTitle( saved
			? "The lobby could not share this world. It has been saved."
			: "The lobby could not share this world, and it could not be saved." );
	}

	void GiveUpOpening()
	{
		Opening = false;
		Networking.Disconnect();
		if ( MenuOpen ) Status = "Could not start the lobby. You are still playing solo.";
		else Notify( "Could not start the lobby" );
	}
}
