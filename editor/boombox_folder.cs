using Overshoot;

namespace Editor;

// Only the project editor can open a folder. The path must stay fixed, never taken from game or network data.
internal static class BoomboxFolder
{
	[EditorEvent.Frame]
	static void Register() => Radio.OpenMusicDirectory ??= OpenMusicFolder;

	static bool OpenMusicFolder()
	{
		var data = Sandbox.FileSystem.Data;
		data.CreateDirectory( Radio.MusicFolder );
		string folder = data.GetFullPath( Radio.MusicFolder );
		if ( string.IsNullOrEmpty( folder ) ) return false;
		EditorUtility.OpenFolder( folder );
		return true;
	}
}
