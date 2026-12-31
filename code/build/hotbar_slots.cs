namespace Overshoot;

internal sealed class HotbarSlots
{
	public const int Count = 9;
	const string SavePath = "overshoot/hotbar.json";

	readonly string[] keys = BuildItem.Defaults.ToArray();

	public IReadOnlyList<string> Keys => keys;
	public string this[int slot] => keys[slot];

	public int SlotOf( string key ) => Array.IndexOf( keys, key );

	public void Load()
	{
		try
		{
			var saved = FileSystem.Data.ReadJsonOrDefault<string[]>( SavePath, null );
			if ( saved == null || saved.Length != Count ) return;
			for ( int i = 0; i < Count; i++ ) keys[i] = KnownKeyOrEmpty( saved[i] );
		}
		catch ( Exception e ) { Log.Warning( $"Hotbar not read: {e.Message}" ); }
	}

	public void Assign( int slot, string key )
	{
		if ( !IsSlot( slot ) ) return;
		key = KnownKeyOrEmpty( key );
		if ( keys[slot] == key ) return;
		keys[slot] = key;
		Save();
	}

	public void Swap( int a, int b )
	{
		if ( !IsSlot( a ) || !IsSlot( b ) || a == b ) return;
		(keys[a], keys[b]) = (keys[b], keys[a]);
		Save();
	}

	void Save() => LocalFile.SaveJson( SavePath, keys, "Hotbar" );

	static bool IsSlot( int slot ) => slot is >= 0 and < Count;
	static string KnownKeyOrEmpty( string key ) => BuildItem.Find( key )?.Key ?? "";
}
