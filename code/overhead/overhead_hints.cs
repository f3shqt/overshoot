namespace Overshoot;

internal sealed class OverheadHints
{
	const string SavePath = "overshoot/overhead.json";
	const float SecondsBetweenLessons = .6f;
	public const string CameraControls = "WASD  Move   ·   Wheel  Zoom   ·   Middle mouse  Turn";
	public const string HeightControls = "Ctrl + wheel  Height";

	readonly HintMemory lessons;
	string unfiltered = "";
	RealTimeUntil nextLesson;

	public string Line { get; private set; } = "";

	OverheadHints( HintMemory lessons ) => this.lessons = lessons;

	public static OverheadHints Load() => new( HintFile.Load( SavePath ) );

	public void Clear() => Line = unfiltered = "";

	public void ShowAlways( string line )
	{
		unfiltered = "";
		Line = line;
	}

	public void ShowUntilLearned( string line )
	{
		unfiltered = line;
		Line = lessons.Filter( line );
	}

	// Keys answer the line of the previous frame, so this has to run before the next line is shown.
	public void LearnFromInput()
	{
		if ( !nextLesson || !lessons.Notice( unfiltered, WasDone ) ) return;
		nextLesson = SecondsBetweenLessons;
		HintFile.Save( SavePath, lessons );
	}

	static bool WasDone( string key ) => key switch
	{
		"WASD" => !Input.AnalogMove.IsNearlyZero(),
		"Wheel" => Input.MouseWheel.y != 0,
		"Middle mouse" => Input.Down( "Orbit" ) && Mouse.Delta.Length > 1,
		"Ctrl + wheel" => Input.Down( "Duck" ) && Input.MouseWheel.y != 0,
		"R" => Input.Pressed( "Rotate" ),
		"C" => Input.Pressed( "Duplicate" ),
		"X" => Input.Pressed( "Delete" ),
		"Shift" => Input.Down( "Run" ) && Input.Pressed( "Attack1" ),
		"Click" => Input.Pressed( "Attack1" ),
		"Drag" => Builder.Current?.IsDraggingLine == true && Input.Released( "Attack1" ),
		_ => false
	};
}
