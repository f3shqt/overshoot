namespace Overshoot;

/// <summary>This game's own data folder.</summary>
public sealed class GameShelf : IShelf
{
	public byte[] Read( string path, int limit )
	{
		var data = FileSystem.Data;
		if ( !data.FileExists( path ) ) return null;
		// An impossible size counts as damage. An empty array does the same.
		return data.FileSize( path ) > limit ? Array.Empty<byte>() : data.ReadAllBytes( path ).ToArray();
	}

	public void Write( string path, byte[] bytes )
	{
		FileSystem.Data.CreateDirectory( path[..path.LastIndexOf( '/' )] );
		FileSystem.Data.WriteAllBytes( path, bytes );
	}

	public IEnumerable<string> Folders( string path ) =>
		FileSystem.Data.DirectoryExists( path ) ? FileSystem.Data.FindDirectory( path, "*", false ) : Array.Empty<string>();

	public void Delete( string folder )
	{
		if ( FileSystem.Data.DirectoryExists( folder ) ) FileSystem.Data.DeleteDirectory( folder, true );
	}
}
