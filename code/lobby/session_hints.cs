namespace Overshoot;

public sealed partial class Session
{
	const string HintPath = "overshoot/hints.json";

	static readonly Dictionary<string, string> InputActionByHintKey = new()
	{
		["E"] = "Use",
		["R"] = "Rotate",
		["C"] = "Duplicate",
		["X"] = "Delete",
		["Z"] = "Undo",
		["T"] = "Restart",
		["G"] = "SetStart",
		["B"] = "BuildTool",
		["F"] = "Overhead",
		["Tab"] = "Palette",
		["Space"] = "Jump",
		["Shift"] = "Run",
		["Ctrl"] = "Duck",
		["Click"] = "Attack1",
		["Right click"] = "Attack2"
	};

	HintMemory hintMemory;
	string previousFullHint = "";
	bool wasDraggingLine;

	public string Hint { get; private set; } = "";

	static bool IsDraggingLine => Builder.Current?.Count > 1;

	void UpdateHint()
	{
		if ( !Control )
		{
			Hint = previousFullHint = "";
			return;
		}
		if ( BuildView.Overhead )
		{
			Hint = OverheadEditor.Current?.Hint ?? "";
			previousFullHint = "";
			return;
		}
		// A key pressed now answers last frame's hint. The part that reacts to the key runs later.
		if ( hintMemory.Notice( previousFullHint, WasJustDone ) ) HintFile.Save( HintPath, hintMemory );
		wasDraggingLine = IsDraggingLine;
		previousFullHint = FullHint();
		Hint = hintMemory.Filter( previousFullHint );
	}

	static string FullHint()
	{
		var radioHint = Radio.Current?.Hint;
		return string.IsNullOrEmpty( radioHint ) ? Builder.Current?.Hint ?? "" : radioHint;
	}

	bool WasJustDone( string hintKey )
	{
		if ( hintKey == "Drag" ) return IsDraggingLine && !wasDraggingLine;
		return InputActionByHintKey.TryGetValue( hintKey, out var action ) && Input.Pressed( action );
	}
}
