namespace Overshoot;

internal sealed class WorldSave
{
	public static readonly WorldSave None = new( null, "", "", 0, onDisk: false );

	readonly Archive archive;
	readonly string id;
	readonly long createdTicks;
	int savedRevision;
	bool onDisk;

	public string Name { get; }
	public bool HasFolder => id.Length > 0;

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

	public void Write( Course course )
	{
		archive.Save( id, Name, createdTicks, CourseState.Capture( course ) );
		savedRevision = course.Revision;
		onDisk = true;
	}
}
