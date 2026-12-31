namespace Overshoot;

public sealed class GameDataStorage : ISaveStorage
{
	static readonly byte[] CountsAsDamaged = Array.Empty<byte>();

	public byte[] ReadOrNull( string path, int maxBytes )
	{
		var data = FileSystem.Data;
		if ( !data.FileExists( path ) ) return null;
		return data.FileSize( path ) > maxBytes ? CountsAsDamaged : data.ReadAllBytes( path ).ToArray();
	}

	public void Write( string path, byte[] bytes )
	{
		var folder = path[..path.LastIndexOf( '/' )];
		FileSystem.Data.CreateDirectory( folder );
		FileSystem.Data.WriteAllBytes( path, bytes );
	}

	public IEnumerable<string> Folders( string path ) =>
		FileSystem.Data.DirectoryExists( path ) ? FileSystem.Data.FindDirectory( path, "*", false ) : Array.Empty<string>();

	public void Delete( string folder )
	{
		if ( FileSystem.Data.DirectoryExists( folder ) ) FileSystem.Data.DeleteDirectory( folder, true );
	}
}
