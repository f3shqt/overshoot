namespace Overshoot;

internal sealed class BuildLessons
{
	public const string Rotate = "rotate", Line = "line", Size = "size", Select = "select", Move = "move", Copy = "copy", Remove = "remove", ClearRock = "rock";

	const string SavePath = "overshoot/build-hints.json";

	HintMemory memory = new();

	public void Load() => memory = HintFile.Load( SavePath );

	public void Practise( string lesson )
	{
		if ( memory.Practise( lesson ) ) HintFile.Save( SavePath, memory );
	}

	public string Tips( params (string Lesson, string Text)[] tips ) =>
		HintMemory.Join( tips.Where( tip => !memory.HasLearned( tip.Lesson ) ).Select( tip => tip.Text ).ToArray() );
}
