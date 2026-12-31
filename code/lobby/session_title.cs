namespace Overshoot;

public sealed partial class Session
{
	readonly Archive archive = new( new GameDataStorage() );
	List<SavedWorld> saves = new();

	public IReadOnlyList<SavedWorld> Saves => saves;
	public SavedWorld Latest => saves.FirstOrDefault( save => save.Playable );

	bool CanChooseWorld => AtTitle && !Busy && Host;

	void ShowTitle( string message = "" )
	{
		using var scope = Scene.Push();
		ClearWorld();
		AtTitle = true;
		Online = MenuOpen = Busy = LeaveBlockedByFailedSave = LastSaveFailed = waitingForLobby = Opening = false;
		WorldName = Notice = "";
		worldSave = WorldSave.None;
		Status = message;
		RefreshSaves();
		var preset = Worlds.Find( Latest?.Preset ?? "" ) ?? Worlds.All[0];
		CreateTitleBackdrop( CreateNewCourse( preset ) );
		Menu?.Opened();
	}

	void DisconnectAndShowTitle( string message = "" )
	{
		if ( Online || Opening ) Networking.Disconnect();
		if ( IsValid ) ShowTitle( message );
	}

	void RefreshSaves()
	{
		saves = new();
		if ( !Host ) return;
		try { saves = archive.ListNewestFirst(); }
		catch ( Exception ) { Status = "Saved worlds are unavailable."; }
	}

	public SavedWorld Rename( SavedWorld save, string name ) => ManageSaves( () => archive.Rename( save.Id, name ) );
	public SavedWorld Duplicate( SavedWorld save ) => ManageSaves( () => archive.Duplicate( save.Id ) );

	public void Delete( SavedWorld save ) => ManageSaves( () =>
	{
		archive.Delete( save.Id );
		return null;
	} );

	SavedWorld ManageSaves( Func<SavedWorld> manage )
	{
		if ( !CanChooseWorld ) return null;
		Status = "";
		SavedWorld result = null;
		string problem = "";
		try { result = manage(); }
		catch ( SaveException e ) { problem = $"{e.Message}."; }
		catch ( Exception ) { problem = "That did not work. Your files are unchanged."; }
		RefreshSaves();
		if ( problem.Length > 0 ) Status = problem;
		return result;
	}
}
