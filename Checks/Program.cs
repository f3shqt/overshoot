using Overshoot;
// Offline logic checks. Add a static class with a public static void Run( Check check ) and it is found by name.
public sealed class Check
{
	public int Failed, Passed;
	public void That( bool ok, string what ) { if ( ok ) Passed++; else { Failed++; Console.WriteLine( "FAIL  " + what ); } }
	public void Near( float a, float b, float tolerance, string what ) => That( MathF.Abs( a - b ) <= tolerance, $"{what}: {a} vs {b}" );
	public void Note( string text ) => Console.WriteLine( "      " + text );
}
public static class Program
{
	public static int Main( string[] args )
	{
		var check = new Check();
		foreach ( var type in typeof( Program ).Assembly.GetTypes().Where( t => t.Name.EndsWith( "Checks" ) ).OrderBy( t => t.Name ) )
		{
			if ( args.Length > 0 && !args.Any( a => type.Name.Contains( a, StringComparison.OrdinalIgnoreCase ) ) ) continue;
			int before = check.Failed;
			var clock = System.Diagnostics.Stopwatch.StartNew();
			try { type.GetMethod( "Run" ).Invoke( null, new object[] { check } ); }
			catch ( Exception e ) { check.That( false, $"{type.Name} threw {e.InnerException ?? e}" ); }
			Console.WriteLine( $"{(check.Failed == before ? "ok  " : "BAD ")}  {type.Name}  {clock.ElapsedMilliseconds} ms" );
		}
		Console.WriteLine( $"{check.Passed} passed, {check.Failed} failed" );
		return check.Failed == 0 ? 0 : 1;
	}
}
