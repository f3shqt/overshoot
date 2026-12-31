namespace Overshoot;

internal abstract class BuildTool( Workbench bench )
{
	protected Workbench Bench => bench;
	protected Course Course => bench.Course;
	protected BuilderEye Eye => bench.Eye;
	protected PlacementPlanner Planner => bench.Planner;

	public abstract bool InGesture { get; }

	public abstract void Update();
	protected abstract void EndGesture();

	/// <summary>Takes the preview away but keeps what is selected or carried.</summary>
	public void Rest()
	{
		if ( InGesture ) StopGesture();
		ClearPreview();
	}

	public virtual void LetGo()
	{
		StopGesture();
		ClearPreview();
	}

	protected void StopGesture()
	{
		EndGesture();
		bench.Count = 0;
	}

	protected virtual void ClearPreview() => bench.ClearPreview();
}
