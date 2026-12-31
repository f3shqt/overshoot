namespace Overshoot;

// A hint line is made of parts like "R  Rotate" or "Drag for a line", joined by dots. A part without a key,
// such as "Blocked" or "12 parts", is news and always stays.
public sealed class HintMemory
{
	public const int Enough = 3;
	const int MaxLessons = 64, MaxLessonLength = 39;
	const char PartDot = '·';
	const string PartSeparator = "   ·   ", KeySeparator = "  ";
	const string DragKey = "Drag";

	readonly Dictionary<string, int> done = new();
	public IReadOnlyDictionary<string, int> Done => done;

	public HintMemory( IReadOnlyDictionary<string, int> saved = null )
	{
		foreach ( var (lesson, times) in saved ?? new Dictionary<string, int>() )
			if ( done.Count < MaxLessons && lesson is { Length: > 0 and <= MaxLessonLength } ) done[lesson] = Math.Clamp( times, 0, Enough );
	}

	public static string Join( params string[] parts ) => string.Join( PartSeparator, parts.Where( part => part.Length > 0 ) );

	public string Filter( string hint ) =>
		string.Join( PartSeparator, PartsOf( hint ).Where( part => KeyOrNull( part ) == null || !HasLearned( LessonOf( part ) ) ) );

	public bool Notice( string hint, Func<string, bool> pressed )
	{
		bool learned = false;
		foreach ( var part in PartsOf( hint ) )
			if ( KeyOrNull( part ) is { } key && pressed( key ) ) learned |= Practise( LessonOf( part ) );
		return learned;
	}

	public bool Practise( string lesson )
	{
		int timesDone = done.GetValueOrDefault( lesson );
		bool noRoomForNewLesson = timesDone == 0 && done.Count >= MaxLessons;
		if ( timesDone >= Enough || noRoomForNewLesson ) return false;
		done[lesson] = timesDone + 1;
		return true;
	}

	public bool HasLearned( string lesson ) => done.GetValueOrDefault( lesson ) >= Enough;

	static IEnumerable<string> PartsOf( string hint ) =>
		(hint ?? "").Split( PartDot, StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries );

	static string KeyOrNull( string part )
	{
		if ( part.StartsWith( DragKey + " " ) ) return DragKey;
		int keyLength = part.IndexOf( KeySeparator );
		return keyLength > 0 ? part[..keyLength] : null;
	}

	// "R  Size 200" is one lesson at every size.
	static string LessonOf( string part ) => new string( part.Where( letter => !char.IsDigit( letter ) ).ToArray() ).Trim();
}
