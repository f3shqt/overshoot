namespace Overshoot;

internal sealed class RadioFolder
{
	const int MaxFiles = 5000;

	string[] files = Array.Empty<string>();

	internal RadioManifest Library { get; private set; } = new( 1, Array.Empty<string>() );
	internal bool IsEmpty => files.Length == 0;
	internal string FullPath => FileSystem.Data.GetFullPath( Radio.MusicFolder );

	internal string FileAt( int index ) => index < files.Length ? files[index] : null;

	internal void Create() => FileSystem.Data.CreateDirectory( Radio.MusicFolder );

	internal void Scan()
	{
		Create();
		var found = FileSystem.Data.FindFile( Radio.MusicFolder, "*", false )
			.Select( path => path.Replace( '\\', '/' ).Split( '/' ).Last() )
			.Where( IsMusicFile )
			.Take( MaxFiles )
			.ToList();
		found.Sort( StringComparer.OrdinalIgnoreCase );
		if ( found.SequenceEqual( files ) ) return;
		files = found.ToArray();
		Library = new( Library.Revision + 1, RadioManifest.UniqueTitles( files ) );
	}

	static bool IsMusicFile( string name ) =>
		!name.Contains( ':' ) && !name.StartsWith( "." ) && RadioLimits.Listed( name ) && FileSystem.Data.FileExists( $"{Radio.MusicFolder}/{name}" );
}
