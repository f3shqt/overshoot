namespace Overshoot;

/// <summary>The one hint line. What a player has learned stays on this computer and never goes into a world.</summary>
public sealed partial class Session
{
	const string HintFile = "overshoot/hints.json";
	HintMemory lessons;
	string shown = "";
	bool stretching;

	/// <summary>What the HUD writes above the hotbar, or empty.</summary>
	public string Hint { get; private set; } = "";

	void LoadHints()
	{
		Dictionary<string, int> saved = null;
		try { saved = FileSystem.Data.ReadJsonOrDefault<Dictionary<string, int>>( HintFile, null ); }
		catch ( Exception ) { /* A broken file only means the hints come back. */ }
		lessons = new( saved );
	}

	void WatchHints()
	{
		if ( !Control ) { Hint = shown = ""; return; }
		if ( BuildView.Overhead )
		{
			Hint = OverheadEditor.Current?.Hint ?? "";
			shown = "";
			return;
		}
		// The key went down while last frame's line was still on screen. The part that answers it runs later.
		if ( lessons.Notice( shown, Did ) )
		{
			try
			{
				FileSystem.Data.CreateDirectory( "overshoot" );
				FileSystem.Data.WriteJson( HintFile, new Dictionary<string, int>( lessons.Done ) );
			}
			catch ( Exception e ) { Log.Warning( $"Hints not saved: {e.Message}" ); }
		}
		stretching = Builder.Current?.Count > 1;
		shown = Buggy.Hint;
		if ( string.IsNullOrEmpty( shown ) ) shown = Radio.Current?.Hint;
		if ( string.IsNullOrEmpty( shown ) ) shown = Builder.Current?.Hint ?? "";
		Hint = lessons.Filter( shown );
	}

	bool Did( string key ) => key switch
	{
		"E" => Input.Pressed( "Use" ),
		"R" => Input.Pressed( "Rotate" ),
		"C" => Input.Pressed( "Duplicate" ),
		"X" => Input.Pressed( "Delete" ),
		"Z" => Input.Pressed( "Undo" ),
		"T" => Input.Pressed( "Restart" ),
		"G" => Input.Pressed( "SetStart" ),
		"Q" => Input.Pressed( "CameraMode" ),
		"B" => Input.Pressed( "BuildTool" ),
		"F" => Input.Pressed( "Overhead" ),
		"Tab" => Input.Pressed( "Palette" ),
		"Space" => Input.Pressed( "Jump" ),
		"Shift" => Input.Pressed( "Run" ),
		"Ctrl" => Input.Pressed( "Duck" ),
		"Click" => Input.Pressed( "Attack1" ),
		"Right click" => Input.Pressed( "Attack2" ),
		"Drag" => Builder.Current?.Count > 1 && !stretching,
		_ => false
	};
}
