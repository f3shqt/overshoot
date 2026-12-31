namespace Overshoot;

public static class HintFile
{
	public static HintMemory Load( string path )
	{
		try { return new( FileSystem.Data.ReadJsonOrDefault<Dictionary<string, int>>( path, null ) ); }
		catch ( Exception ) { return new(); }
	}

	public static void Save( string path, HintMemory memory ) =>
		LocalFile.SaveJson( path, new Dictionary<string, int>( memory.Done ), "Hints" );
}
