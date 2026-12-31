sealed class MemoryStorage : ISaveStorage
{
	readonly Dictionary<string, byte[]> files = new();

	public bool Fails { get; set; }

	public byte[] ReadOrNull( string path, int maxBytes ) => files.GetValueOrDefault( path );
	public void Write( string path, byte[] data ) => files[path] = Fails ? throw new InvalidOperationException( "Disk full" ) : data;
	public IEnumerable<string> Folders( string path ) => files.Keys.Select( file => file[..file.LastIndexOf( '/' )] ).Distinct().ToArray();
	public void Delete( string folder )
	{
		foreach ( var file in files.Keys.Where( file => file.StartsWith( folder ) ).ToArray() ) files.Remove( file );
	}

	public void Damage( Func<string, bool> filter )
	{
		foreach ( var file in files.Keys.Where( filter ).ToArray() ) files[file] = new byte[] { 1, 2, 3 };
	}
}
