namespace Overshoot;

internal readonly record struct PlanKey( Vector3 Point, Vector3 Normal, int PieceId, Hand Hand, int Revision, bool Copying = false, DragCount DragCount = default );

internal sealed record PlacementPlan( Piece[] Pieces, Change Change, string Problem );

internal sealed class PlacementPlanner( Workbench bench )
{
	const float RecheckSeconds = .25f;
	const int FineTurnsPerCircle = 24, FastFineTurns = 3;

	TimeUntil recheckDue;

	public Hand Hand { get; set; }
	public PlacementPlan Plan { get; private set; }
	public PlanKey Key { get; set; }
	public bool RecheckDue => recheckDue;

	public PlanKey KeyFor( Aim aim, bool copying = false )
	{
		var wholeUnits = new Vector3( MathF.Round( aim.Point.x ), MathF.Round( aim.Point.y ), MathF.Round( aim.Point.z ) );
		return new( wholeUnits, aim.Normal, aim.PieceId, Hand, bench.Course.Revision, copying );
	}

	public bool AlreadyShows( PlanKey next, IEnumerable<Piece> pieces ) =>
		Plan != null && !RecheckDue && Key.Revision == next.Revision && Key.Copying == next.Copying && Plan.Pieces.SequenceEqual( pieces );

	public void Show( PlacementPlan plan, Func<int, GhostLook> lookOf )
	{
		recheckDue = RecheckSeconds;
		Plan = plan;
		bench.Previews.ShowGhosts( plan.Pieces, lookOf );
	}

	public void PlanAgain() => Key = default;

	public void Forget()
	{
		Plan = null;
		PlanAgain();
	}

	public void ForgetAndHide()
	{
		Forget();
		bench.Previews.HideGhosts();
	}

	public void RotateHand( bool onBuildingGrid )
	{
		bench.Lessons.Practise( BuildLessons.Rotate );
		bool running = Input.Down( "Run" );
		Hand = onBuildingGrid
			? Hand with { QuarterTurns = Placing.WrapQuarter( Hand.QuarterTurns + (running ? -1 : 1) ) }
			: Hand with { FineTurns = (Hand.FineTurns + (running ? FastFineTurns : 1)) % FineTurnsPerCircle };
	}
}
