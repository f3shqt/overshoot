namespace Overshoot;

internal sealed class WorldSave
{
	const float AutosaveSeconds = 90;

	public static readonly WorldSave None = new( null, "", "", 0, onDisk: false );

	readonly Archive archive;
	readonly string id;
	readonly long createdTicks;
	int savedRevision;
	bool onDisk;
	TimeUntil nextAutosave;

	public string Name { get; }
	public bool HasFolder => id.Length > 0;
	public bool LastWriteFailed { get; private set; }

	public WorldSave( Archive archive, string id, string name, long createdTicks, bool onDisk )
	{
		this.archive = archive;
		this.id = id;
		this.createdTicks = createdTicks;
		this.onDisk = onDisk;
		Name = name;
	}

	public void StartTracking( Course course ) => savedRevision = course.Revision;
	public bool HasNewChanges( Course course ) => course.Revision != savedRevision;
	public bool IsUpToDate( Course course ) => onDisk && !HasNewChanges( course );

	public void PostponeAutosave() => nextAutosave = AutosaveSeconds;

	/// <summary>False only when a save was due and failed.</summary>
	public bool TryAutosave( Course course )
	{
		if ( !nextAutosave ) return true;
		PostponeAutosave();
		return !HasNewChanges( course ) || TryWrite( course );
	}

	public bool TryWrite( Course course )
	{
		PostponeAutosave();
		try
		{
			Write( course );
			LastWriteFailed = false;
		}
		catch ( Exception e )
		{
			Log.Warning( $"Save failed: {e.Message}" );
			LastWriteFailed = true;
		}
		return !LastWriteFailed;
	}

	void Write( Course course )
	{
		archive.Save( id, Name, createdTicks, CourseState.Capture( course ) );
		savedRevision = course.Revision;
		onDisk = true;
	}
}
