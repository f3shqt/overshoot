namespace Overshoot;

/// <summary>Leaves out what the player has already done three times. A hint is made of parts like "R  Rotate" or
/// "Drag for a line", joined by dots. Anything else, such as "Blocked" or "12 parts", is news and always stays.</summary>
public sealed class HintMemory
{
	public const int Enough = 3;
	const int MaxLessons = 64;
	const string Between = "   ·   ";
	readonly Dictionary<string, int> done = new();
	public IReadOnlyDictionary<string, int> Done => done;

	public HintMemory( IReadOnlyDictionary<string, int> saved = null )
	{
		foreach ( var (lesson, times) in saved ?? new Dictionary<string, int>() )
			if ( done.Count < MaxLessons && lesson is { Length: > 0 and < 40 } ) done[lesson] = Math.Clamp( times, 0, Enough );
	}

	static IEnumerable<string> Parts( string hint ) => (hint ?? "").Split( '·', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries );

	/// <summary>The key a part teaches, or null when it teaches nothing.</summary>
	static string KeyOf( string part )
	{
		if ( part.StartsWith( "Drag " ) ) return "Drag";
		int gap = part.IndexOf( "  " );
		return gap > 0 ? part[..gap] : null;
	}

	// "R  Size 200" is one lesson at every size.
	static string Lesson( string part ) => new string( part.Where( c => !char.IsDigit( c ) ).ToArray() ).Trim();

	public string Filter( string hint ) =>
		string.Join( Between, Parts( hint ).Where( p => KeyOf( p ) == null || done.GetValueOrDefault( Lesson( p ) ) < Enough ) );

	/// <summary>Count what was just done while its hint was on screen. True when there is something new to remember.</summary>
	public bool Notice( string hint, Func<string, bool> pressed )
	{
		bool learned = false;
		foreach ( var part in Parts( hint ) )
		{
			if ( KeyOf( part ) is not { } key || !pressed( key ) ) continue;
			var lesson = Lesson( part );
			int times = done.GetValueOrDefault( lesson );
			if ( times >= Enough || times == 0 && done.Count >= MaxLessons ) continue;
			done[lesson] = times + 1;
			learned = true;
		}
		return learned;
	}
}
