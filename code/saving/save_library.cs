namespace Overshoot;

internal sealed record OpenedSave( WorldSave Save, CourseState State, bool RecoveredFromDamage );

internal sealed class SaveLibrary( ISaveStorage storage )
{
	readonly Archive archive = new( storage );

	public IReadOnlyList<SavedWorld> Saves { get; private set; } = Array.Empty<SavedWorld>();
	public SavedWorld Latest => Saves.FirstOrDefault( save => save.Playable );
	public string Problem { get; private set; } = "";

	public void Refresh()
	{
		Saves = Array.Empty<SavedWorld>();
		Problem = "";
		try { Saves = archive.ListNewestFirst(); }
		catch ( Exception ) { Problem = "Saved worlds are unavailable."; }
	}

	public WorldSave StartNew( string presetName ) =>
		new( archive, Archive.NewId(), UnusedNameLike( presetName ), DateTime.UtcNow.Ticks, onDisk: false );

	string UnusedNameLike( string presetName )
	{
		var name = presetName;
		for ( int number = 2; Saves.Any( save => save.Name == name ); number++ ) name = $"{presetName} {number}";
		return name;
	}

	public OpenedSave OpenOrNull( SavedWorld saved )
	{
		try
		{
			var (file, recoveredFromDamage) = archive.Open( saved.Id );
			if ( CourseState.DecodeOrNull( file?.EncodedCourse ) is not { } state ) return null;
			return new( new WorldSave( archive, saved.Id, file.Name, file.CreatedTicks, onDisk: true ), state, recoveredFromDamage );
		}
		catch ( Exception ) { return null; }
	}

	public SavedWorld Rename( SavedWorld save, string name ) => Manage( () => archive.Rename( save.Id, name ) );
	public SavedWorld Duplicate( SavedWorld save ) => Manage( () => archive.Duplicate( save.Id ) );

	public void Delete( SavedWorld save ) => Manage( () =>
	{
		archive.Delete( save.Id );
		return null;
	} );

	SavedWorld Manage( Func<SavedWorld> manage )
	{
		SavedWorld result = null;
		string problem = "";
		try { result = manage(); }
		catch ( SaveException e ) { problem = $"{e.Message}."; }
		catch ( Exception ) { problem = "That did not work. Your files are unchanged."; }
		Refresh();
		if ( problem.Length > 0 ) Problem = problem;
		return result;
	}
}
