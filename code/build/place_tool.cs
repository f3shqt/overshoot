namespace Overshoot;

internal sealed class PlaceTool( Workbench bench ) : BuildTool( bench )
{
	const float MinDragApproach = .01f;

	bool dragging;
	Spot dragStart;
	Vector3 dragStartPoint;
	DragCount dragCount;

	public override bool InGesture => dragging;

	public override void Update()
	{
		var info = PieceInfo.Of( Planner.Hand.Kind );
		if ( dragging )
		{
			if ( Eye.AcceptsClicks ) StretchDrag();
		}
		else
		{
			if ( Input.Pressed( "Delete" ) ) Bench.RemoveAimed();
			if ( Input.Pressed( "Rotate" ) ) Planner.RotateHand( info.IsStructure );
			PreviewAimedSpot( info.IsStructure );
			if ( Eye.Clicked && Planner.Plan != null )
			{
				dragging = true;
				dragCount = default;
			}
		}
		if ( dragging && !Input.Down( "Attack1" ) ) FinishDrag();

		Bench.Hint = dragging && Bench.Count > 1 ? $"{Bench.Count} parts"
			: Planner.Plan?.Problem ?? Bench.Lessons.Tips( (BuildLessons.Rotate, "R  Rotate"), (BuildLessons.Line, info.CanDragLine ? "Drag for a line" : "") );
	}

	protected override void EndGesture() => dragging = false;

	void PreviewAimedSpot( bool onBuildingGrid )
	{
		var aim = Eye.CastForPlacing( Placing.AimFilter( Planner.Hand.Kind ), onBuildingGrid );
		if ( onBuildingGrid ) Bench.Previews.ShowGrid( Course, aim );
		else Bench.Previews.HideGrid();
		if ( !aim.Hit )
		{
			Planner.ForgetAndHide();
			return;
		}
		var key = Planner.KeyFor( aim );
		if ( key == Planner.Key && !Planner.RecheckDue ) return;
		var spot = Placing.At( Course, aim, Planner.Hand );
		bool alreadyPlanned = Planner.AlreadyShows( key, new[] { spot.Piece } );
		Planner.Key = key;
		dragStart = spot;
		dragStartPoint = aim.Point;
		if ( !alreadyPlanned ) PlanSpots( new() { spot } );
	}

	void StretchDrag()
	{
		var eye = Eye.Ray;
		var first = dragStart.Piece;
		var up = first.Info.IsPad ? first.Rotation.Up : Vector3.Up;
		float approach = Vector3.Dot( eye.Forward, up ), gap = Vector3.Dot( dragStartPoint - eye.Position, up );
		bool aimedAtPlane = MathF.Abs( approach ) > MinDragApproach && gap / approach > 0;
		if ( aimedAtPlane )
			dragCount = DragFill.Count( first, eye.Position + eye.Forward * MathF.Min( gap / approach, Eye.Reach ) - dragStartPoint );
		var key = Planner.Key with { DragCount = dragCount, Revision = Course.Revision };
		if ( key == Planner.Key ) return;
		Planner.Key = key;
		PlanDrag();
		Bench.Count = Planner.Plan.Pieces.Length;
	}

	void FinishDrag()
	{
		bool releasedOverPanel = !Eye.AcceptsClicks;
		if ( releasedOverPanel )
		{
			LetGo();
			return;
		}
		StopGesture();
		// Someone may have stepped into the line since it was last looked at.
		PlanDrag();
		if ( Planner.Plan.Change != null )
		{
			if ( Bench.TrySubmit( Planner.Plan.Change ) && Planner.Plan.Pieces.Length > 1 ) Bench.Lessons.Practise( BuildLessons.Line );
		}
		else if ( Planner.Plan.Problem != null ) Bench.Session.Notify( Planner.Plan.Problem );
		Planner.PlanAgain();
	}

	void PlanDrag() => PlanSpots( DragFill.Spots( Course, dragStart, dragCount ) );

	void PlanSpots( List<Spot> spots )
	{
		var outcome = DragFill.Settle( Course, spots, Bench.RiderBodies );
		Planner.Show( new( spots.Select( spot => spot.Piece ).ToArray(), outcome.Change, outcome.Problem ),
			i => outcome.CanStand[i] ? GhostLook.Valid : GhostLook.Invalid );
	}
}
