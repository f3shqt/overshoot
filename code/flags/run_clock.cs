namespace Overshoot;

/// <summary>One rider's run through a course. Flags are only IDs here.</summary>
public sealed class RunClock
{
	const float ResultShown = 5;

	/// <summary>Best is null the first time a course is finished.</summary>
	public readonly record struct Result( float Seconds, int Checkpoints, Result.Record? Best )
	{
		public readonly record struct Record( float Seconds, int Checkpoints );
		public int Missed => Math.Max( 0, (Best?.Checkpoints ?? 0) - Checkpoints );
		/// <summary>Skipping a checkpoint never beats a run that took it.</summary>
		public bool Beats => Best is not Record best || Checkpoints > best.Checkpoints || Checkpoints == best.Checkpoints && Seconds < best.Seconds;
	}

	readonly HashSet<int> reached = new();
	readonly Dictionary<(int Start, int Finish), Result.Record> records = new();
	int start;
	float sinceFinish;

	public bool Running { get; private set; }
	public bool Waiting => start != 0 && !Running;
	public float Seconds { get; private set; }
	public IReadOnlySet<int> Reached => reached;
	public Result? Finished { get; private set; }
	public bool Shown => Running || Waiting || Finished != null && sinceFinish < ResultShown;

	/// <summary>Standing at the start. The time begins with <see cref="Go"/>.</summary>
	public void WaitAt( int startFlag )
	{
		if ( Running ) Reset();
		reached.Clear();
		start = startFlag;
	}

	public void Go()
	{
		if ( !Waiting ) return;
		Running = true;
		Seconds = 0;
		Finished = null;
	}

	public void Advance( float seconds )
	{
		if ( Running ) Seconds += seconds;
		else sinceFinish += seconds;
	}

	public void Reach( int checkpoint ) => reached.Add( checkpoint );

	public void Finish( int finishFlag )
	{
		if ( !Running ) return;
		var course = (start, finishFlag);
		var result = new Result( Seconds, reached.Count, records.TryGetValue( course, out var best ) ? best : null );
		if ( result.Beats ) records[course] = new( result.Seconds, result.Checkpoints );
		Finished = result;
		Running = false;
		start = 0;
		sinceFinish = 0;
	}

	public void Reset()
	{
		Running = false;
		start = 0;
		Seconds = 0;
		Finished = null;
		reached.Clear();
	}

	/// <summary>Old records mean nothing once the flags have moved.</summary>
	public void ForgetRecords() => records.Clear();
}
