namespace Overshoot;

internal static class LocalFile
{
	const string Folder = "overshoot";

	public static void SaveJson<T>( string path, T value, string whatItHolds )
	{
		try
		{
			FileSystem.Data.CreateDirectory( Folder );
			FileSystem.Data.WriteJson( path, value );
		}
		catch ( Exception e ) { Log.Warning( $"{whatItHolds} not saved: {e.Message}" ); }
	}
}
