namespace Overshoot;

public sealed partial class Session
{
	readonly SaveLibrary library = new( new GameDataStorage() );

	public IReadOnlyList<SavedWorld> Saves => library.Saves;
	public SavedWorld Latest => library.Latest;

	bool CanChooseWorld => AtTitle && !Busy && Host;

	void ShowTitle( string message = "" )
	{
		using var scope = Scene.Push();
		ClearWorld();
		AtTitle = true;
		Online = MenuOpen = Busy = LeaveBlockedByFailedSave = waitingForLobby = Opening = false;
		WorldName = Notice = "";
		worldSave = WorldSave.None;
		if ( Host ) library.Refresh();
		Status = library.Problem.Length > 0 ? library.Problem : message;
		var preset = Worlds.Find( Latest?.Preset ?? "" ) ?? Worlds.All[0];
		CreateTitleBackdrop( CreateNewCourse( preset ) );
		Menu?.Opened();
	}

	internal void DisconnectAndShowTitle( string message = "" )
	{
		if ( Online || Opening ) Networking.Disconnect();
		if ( IsValid ) ShowTitle( message );
	}

	public SavedWorld Rename( SavedWorld save, string name ) => CanChooseWorld ? ShowingProblem( library.Rename( save, name ) ) : null;
	public SavedWorld Duplicate( SavedWorld save ) => CanChooseWorld ? ShowingProblem( library.Duplicate( save ) ) : null;

	public void Delete( SavedWorld save )
	{
		if ( !CanChooseWorld ) return;
		library.Delete( save );
		Status = library.Problem;
	}

	SavedWorld ShowingProblem( SavedWorld result )
	{
		Status = library.Problem;
		return result;
	}
}
