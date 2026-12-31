namespace Overshoot;

internal sealed class HintBoard( HintMemory memory, Func<string, bool> isActionPressed, Action<HintMemory> save )
{
	const string SavePath = "overshoot/hints.json";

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

	string previousFullHint = "";
	bool isDraggingLine, wasDraggingLine;

	public string Shown { get; private set; } = "";

	public static HintBoard Load() => new( HintFile.Load( SavePath ), Input.Pressed, memory => HintFile.Save( SavePath, memory ) );

	public void Clear() => Shown = previousFullHint = "";

	public void Show( IReadOnlyList<ITool> tools )
	{
		if ( tools.Select( tool => tool.HintOverride ).FirstOrDefault( hint => hint != null ) is { } hintOverride )
		{
			Shown = hintOverride;
			previousFullHint = "";
			return;
		}
		isDraggingLine = tools.Any( tool => tool.IsDraggingLine );
		// A key pressed now answers last frame's hint. The part that reacts to the key runs later.
		if ( memory.Notice( previousFullHint, WasJustDone ) ) save( memory );
		wasDraggingLine = isDraggingLine;
		previousFullHint = tools.Select( tool => tool.Hint ).FirstOrDefault( hint => hint.Length > 0 ) ?? "";
		Shown = memory.Filter( previousFullHint );
	}

	bool WasJustDone( string hintKey )
	{
		if ( hintKey == "Drag" ) return isDraggingLine && !wasDraggingLine;
		return InputActionByHintKey.TryGetValue( hintKey, out var action ) && isActionPressed( action );
	}
}
