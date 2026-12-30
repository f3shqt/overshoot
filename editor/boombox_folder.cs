using Overshoot;

namespace Editor;

// Only the project editor exposes a folder browser. The button can open
// this single local directory. It never takes a path from game or network data.
internal static class BoomboxFolder
{
	[EditorEvent.Frame]
	static void Register() => Radio.OpenMusicDirectory ??= Open;

	static bool Open()
	{
		var data = Sandbox.FileSystem.Data;
		data.CreateDirectory( Radio.MusicFolder );
		string folder = data.GetFullPath( Radio.MusicFolder );
		if ( string.IsNullOrEmpty( folder ) ) return false;
		EditorUtility.OpenFolder( folder );
		return true;
	}
}
