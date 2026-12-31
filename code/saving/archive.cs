namespace Overshoot;

public interface ISaveStorage
{
	byte[] ReadOrNull( string path, int maxBytes );
	void Write( string path, byte[] data );
	IEnumerable<string> Folders( string path );
	void Delete( string folder );
}

public sealed record SavedWorld( string Id, string Name, string Preset, long SavedTicks, string Problem = "" )
{
	public bool Usable => Problem.Length == 0;
	public bool Playable => Usable && Worlds.Find( Preset ) != null;
}

public readonly record struct OpenedWorld( WorldFile File, bool RecoveredFromDamage );

public sealed class SaveException( string shortMessageForPlayer ) : Exception( shortMessageForPlayer );

public sealed class Archive( ISaveStorage storage )
{
	const string Root = "overshoot/worlds";
	const string FileLetters = "abcdefgh";
	const string CopySuffix = " copy";

	readonly record struct FolderScan( WorldFile Newest, bool HasDamage, string NextPath );

	public static string NewId() => Guid.NewGuid().ToString( "N" );
	static bool IsId( string id ) => Guid.TryParseExact( id, "N", out _ );
	static string FolderOf( string id ) => IsId( id ) ? $"{Root}/{id}" : throw new ArgumentException( "Not a world" );
	static string LastFolderIn( string path ) => path.Replace( '\\', '/' ).TrimEnd( '/' ).Split( '/' ).Last();
	static long NowTicks => DateTime.UtcNow.Ticks;

	public List<SavedWorld> ListNewestFirst() =>
		storage.Folders( Root ).Select( LastFolderIn ).Where( IsId ).Select( DescribeOrNull ).Where( world => world != null )
			.OrderBy( world => !world.Usable ).ThenByDescending( world => world.SavedTicks ).ThenBy( world => world.Id ).ToList();

	SavedWorld DescribeOrNull( string id )
	{
		try { return Open( id ).File is { } file ? Describe( id, file ) : null; }
		catch ( Exception e ) { return new( id, "Unreadable world", "", 0, e is SaveException ? e.Message : "Could not be read" ); }
	}

	static SavedWorld Describe( string id, WorldFile file ) => new( id, file.Name, file.Preset, file.SavedTicks );

	public OpenedWorld Open( string id )
	{
		var folder = Scan( id );
		if ( folder.Newest == null && folder.HasDamage ) throw new SaveException( "Could not be read. Its files have been kept" );
		return new( folder.Newest, folder.HasDamage );
	}

	WorldFile OpenExisting( string id ) => Open( id ).File ?? throw new SaveException( "That world is gone" );

	FolderScan Scan( string id )
	{
		var goodFiles = new List<(string Path, WorldFile File)>();
		string firstFreePath = null;
		bool hasDamage = false;
		foreach ( char letter in FileLetters )
		{
			var path = $"{FolderOf( id )}/world-{letter}.sav";
			var (health, file) = WorldFile.Read( storage.ReadOrNull( path, WorldFile.MaxBytes ) );
			switch ( health )
			{
				case WorldFile.Health.Missing: firstFreePath ??= path; break;
				case WorldFile.Health.Good: goodFiles.Add( (path, file) ); break;
				case WorldFile.Health.Newer: throw new SaveException( "Needs a newer version of the game" );
				default: hasDamage = true; break;
			}
		}
		goodFiles.Sort( ( a, b ) => b.File.Generation.CompareTo( a.File.Generation ) );
		// Two good files take turns. A damaged file is never written over.
		var nextPath = goodFiles.Count > 1 ? goodFiles[^1].Path : firstFreePath;
		return new( goodFiles.FirstOrDefault().File, hasDamage, nextPath );
	}

	public void Save( string id, string name, long createdTicks, CourseState state ) => WriteNextGeneration( id, new()
	{
		Name = name,
		Preset = state.Preset,
		CreatedTicks = createdTicks,
		SavedTicks = NowTicks,
		PieceCount = state.Pieces.Length,
		EncodedCourse = state.Encode()
	} );

	public SavedWorld Rename( string id, string name ) => WriteNextGeneration( id, OpenExisting( id ) with { Name = name } );

	public SavedWorld Duplicate( string id )
	{
		var original = OpenExisting( id );
		return WriteNextGeneration( NewId(), original with { Name = NameOfCopy( original.Name ), CreatedTicks = NowTicks, SavedTicks = NowTicks } );
	}

	static string NameOfCopy( string name )
	{
		int maxOriginalLength = WorldFile.MaxNameLength - CopySuffix.Length;
		return (name.Length > maxOriginalLength ? name[..maxOriginalLength].Trim() : name) + CopySuffix;
	}

	public void Delete( string id ) => storage.Delete( FolderOf( id ) );

	SavedWorld WriteNextGeneration( string id, WorldFile contents )
	{
		var folder = Scan( id );
		if ( folder.Newest != null && folder.Newest.Preset != contents.Preset ) throw new SaveException( "That is a different world" );
		if ( folder.NextPath == null ) throw new SaveException( "Too many damaged files in this save" );
		var next = contents with { Generation = (folder.Newest?.Generation ?? 0) + 1, Name = WorldFile.CleanName( contents.Name ) };
		WriteVerified( folder.NextPath, next.Encode() );
		return Describe( id, next );
	}

	void WriteVerified( string path, byte[] bytes )
	{
		bool readable = WorldFile.Read( bytes ).Health == WorldFile.Health.Good;
		if ( !readable ) throw new SaveException( "This world cannot be saved" );
		storage.Write( path, bytes );
		var written = storage.ReadOrNull( path, WorldFile.MaxBytes );
		if ( written == null || !written.AsSpan().SequenceEqual( bytes ) ) throw new SaveException( "The save could not be verified" );
	}
}
