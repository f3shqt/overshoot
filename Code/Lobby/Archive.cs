namespace Overshoot;

/// <summary>The few file operations saves need. The game uses its data folder and the checks use memory.</summary>
public interface IShelf
{
	/// <summary>Null when there is no such file.</summary>
	byte[] Read( string path, int limit );
	void Write( string path, byte[] data );
	IEnumerable<string> Folders( string path );
	void Delete( string folder );
}

/// <summary>Saved worlds, one folder each. A save goes to a spare file, is read back and compared, and only then
/// counts. The last good file and any damaged file are never written over.</summary>
public sealed class Archive( IShelf shelf )
{
	public const string Root = "overshoot/worlds";
	const string Letters = "abcdefgh";

	/// <param name="Problem">Empty when the world can be opened.</param>
	public sealed record Slot( string Id, string Name, string Preset, long Created, long Saved, int Pieces, bool Recovered, string Problem = "" )
	{
		public bool Usable => Problem.Length == 0;
	}

	static string Folder( string id ) => Guid.TryParseExact( id, "N", out _ ) ? $"{Root}/{id}" : throw new ArgumentException( "Not a world" );
	public static string NewId() => Guid.NewGuid().ToString( "N" );
	static long Now => DateTime.UtcNow.Ticks;

	/// <summary>Newest first. A damaged world is listed with its problem and hides nothing else.</summary>
	public List<Slot> List()
	{
		var slots = new List<Slot>();
		foreach ( var path in shelf.Folders( Root ) )
		{
			var id = path.Replace( '\\', '/' ).TrimEnd( '/' ).Split( '/' ).Last();
			if ( !Guid.TryParseExact( id, "N", out _ ) ) continue;
			try
			{
				var file = Open( id, out bool recovered );
				if ( file != null ) slots.Add( new( id, file.Name, file.Preset, file.Created, file.Saved, file.Pieces, recovered ) );
			}
			catch ( Exception e ) { slots.Add( new( id, "Unreadable world", "", 0, 0, 0, false, e is SaveException ? e.Message : "Could not be read" ) ); }
		}
		return slots.OrderBy( s => !s.Usable ).ThenByDescending( s => s.Saved ).ThenBy( s => s.Id ).ToList();
	}

	/// <summary>Null when the folder is empty. Throws when there are files but none can be used.</summary>
	public WorldFile Open( string id, out bool recovered )
	{
		var file = Scan( id, out recovered, out _ );
		if ( file == null && recovered ) throw new SaveException( "Could not be read. Its files have been kept" );
		return file;
	}

	/// <summary>The newest good file, and where the next one may go. Null target when every place is taken.</summary>
	WorldFile Scan( string id, out bool damaged, out string target )
	{
		var good = new List<(string Path, WorldFile File)>();
		string free = null;
		damaged = false;
		foreach ( char letter in Letters )
		{
			var path = $"{Folder( id )}/world-{letter}.sav";
			switch ( WorldFile.Read( shelf.Read( path, WorldFile.MaxBytes ), out var file ) )
			{
				case WorldFile.Health.Missing: free ??= path; break;
				case WorldFile.Health.Good: good.Add( (path, file) ); break;
				case WorldFile.Health.Newer: throw new SaveException( "Needs a newer version of the game" );
				default: damaged = true; break;
			}
		}
		good.Sort( ( a, b ) => b.File.Generation.CompareTo( a.File.Generation ) );
		// Two good files take turns. A damaged one keeps its place and the next letter is used instead.
		target = good.Count > 1 ? good[^1].Path : free;
		return good.Count > 0 ? good[0].File : null;
	}

	public Slot Save( string id, string name, long created, CourseState state ) =>
		Write( id, name, state.Preset, created, Now, state.Pieces.Length, state.Encode() );

	Slot Write( string id, string name, string preset, long created, long saved, int pieces, byte[] body )
	{
		var last = Scan( id, out _, out var target );
		if ( last != null && last.Preset != preset ) throw new SaveException( "That is a different world" );
		if ( target == null ) throw new SaveException( "Too many damaged files in this save" );
		var next = new WorldFile
		{
			Generation = (last?.Generation ?? 0) + 1, Name = WorldFile.CleanName( name ), Preset = preset,
			Created = created, Saved = saved, Pieces = pieces, Body = body
		};
		var bytes = next.Encode();
		// Never leave a file that this same code would refuse to read.
		if ( WorldFile.Read( bytes, out _ ) != WorldFile.Health.Good ) throw new SaveException( "This world cannot be saved" );
		shelf.Write( target, bytes );
		var check = shelf.Read( target, WorldFile.MaxBytes );
		if ( check == null || !check.AsSpan().SequenceEqual( bytes ) ) throw new SaveException( "The save could not be verified" );
		return new( id, next.Name, preset, created, saved, pieces, false );
	}

	public Slot Rename( string id, string name )
	{
		var file = Open( id, out _ ) ?? throw new SaveException( "That world is gone" );
		return Write( id, name, file.Preset, file.Created, file.Saved, file.Pieces, file.Body );
	}

	public Slot Duplicate( string id )
	{
		var file = Open( id, out _ ) ?? throw new SaveException( "That world is gone" );
		var name = file.Name.Length > WorldFile.MaxName - 5 ? file.Name[..(WorldFile.MaxName - 5)].Trim() : file.Name;
		return Write( NewId(), $"{name} copy", file.Preset, Now, Now, file.Pieces, file.Body );
	}

	public void Delete( string id ) => shelf.Delete( Folder( id ) );
}

/// <summary>Its message is short enough to show to the player.</summary>
public sealed class SaveException( string message ) : Exception( message );
