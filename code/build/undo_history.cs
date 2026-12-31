namespace Overshoot;

internal sealed class UndoHistory
{
	const int MaxSteps = 50;

	readonly record struct Step( Change Change, int? Stroke );
	readonly List<Step> steps = new();

	public bool IsEmpty => steps.Count == 0;

	public void Clear() => steps.Clear();

	public void Add( Change change, int stroke )
	{
		bool isDab = change.Added.Length + change.Removed.Length + change.HiddenScenery.Length == 0;
		if ( isDab && steps.Count > 0 && steps[^1].Stroke == stroke && Grading.Merge( steps[^1].Change, change ) is Change wholeStroke )
		{
			steps[^1] = new( wholeStroke, stroke );
			return;
		}
		steps.Add( new( change, isDab ? stroke : null ) );
		if ( steps.Count > MaxSteps ) steps.RemoveAt( 0 );
	}

	public Change TakeLast()
	{
		var last = steps[^1].Change;
		steps.RemoveAt( steps.Count - 1 );
		return last;
	}
}
