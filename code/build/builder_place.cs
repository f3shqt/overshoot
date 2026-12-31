namespace Overshoot;

public sealed partial class Builder
{
	const float MinDragApproach = .01f;

	bool dragging;
	Spot dragStart;
	Vector3 dragStartPoint;
	DragCount dragCount;

	void PlaceUpdate()
	{
		var info = PieceInfo.Of( planner.Hand.Kind );
		if ( dragging )
		{
			if ( bench.Eye.AcceptsClicks ) StretchDrag();
		}
		else
		{
			if ( Input.Pressed( "Duplicate" ) && bench.Eye.HoveredPieceId() is int hovered )
			{
				Take( EditToolKey );
				PickUp( new[] { hovered }, copy: true );
				return;
			}
			if ( Input.Pressed( "Delete" ) ) bench.RemoveAimed();
			if ( Input.Pressed( "Rotate" ) ) planner.RotateHand( info.IsStructure );
			PreviewAimedSpot( info.IsStructure );
			if ( bench.Eye.Clicked && planner.Plan != null )
			{
				dragging = true;
				dragCount = default;
			}
		}
		if ( dragging && !Input.Down( "Attack1" ) ) FinishDrag();

		bench.Hint = dragging && Count > 1 ? $"{Count} parts"
			: planner.Plan?.Problem ?? bench.Lessons.Tips( (BuildLessons.Rotate, "R  Rotate"), (BuildLessons.Line, info.CanDragLine ? "Drag for a line" : "") );
	}

	void PreviewAimedSpot( bool onBuildingGrid )
	{
		var aim = bench.Eye.CastForPlacing( Placing.AimFilter( planner.Hand.Kind ), onBuildingGrid );
		if ( onBuildingGrid ) bench.Previews.ShowGrid( course, aim );
		else bench.Previews.HideGrid();
		if ( !aim.Hit )
		{
			planner.ForgetAndHide();
			return;
		}
		var key = planner.KeyFor( aim );
		if ( key == planner.Key && !planner.RecheckDue ) return;
		var spot = Placing.At( course, aim, planner.Hand );
		bool alreadyPlanned = planner.AlreadyShows( key, new[] { spot.Piece } );
		planner.Key = key;
		dragStart = spot;
		dragStartPoint = aim.Point;
		if ( !alreadyPlanned ) PlanSpots( new() { spot } );
	}

	void StretchDrag()
	{
		var eye = bench.Eye.Ray;
		var first = dragStart.Piece;
		var up = first.Info.IsPad ? first.Rotation.Up : Vector3.Up;
		float approach = Vector3.Dot( eye.Forward, up ), gap = Vector3.Dot( dragStartPoint - eye.Position, up );
		bool aimedAtPlane = MathF.Abs( approach ) > MinDragApproach && gap / approach > 0;
		if ( aimedAtPlane )
			dragCount = DragFill.Count( first, eye.Position + eye.Forward * MathF.Min( gap / approach, bench.Eye.Reach ) - dragStartPoint );
		var key = planner.Key with { DragCount = dragCount, Revision = course.Revision };
		if ( key == planner.Key ) return;
		planner.Key = key;
		PlanDrag();
		bench.Count = planner.Plan.Pieces.Length;
	}

	void FinishDrag()
	{
		bool releasedOverPanel = !bench.Eye.AcceptsClicks;
		if ( releasedOverPanel )
		{
			LetGo();
			return;
		}
		dragging = false;
		bench.Count = 0;
		// Someone may have stepped into the line since it was last looked at.
		PlanDrag();
		if ( planner.Plan.Change != null )
		{
			if ( bench.TrySubmit( planner.Plan.Change ) && planner.Plan.Pieces.Length > 1 ) bench.Lessons.Practise( BuildLessons.Line );
		}
		else if ( planner.Plan.Problem != null ) session.Notify( planner.Plan.Problem );
		planner.PlanAgain();
	}

	void PlanDrag() => PlanSpots( DragFill.Spots( course, dragStart, dragCount ) );

	void PlanSpots( List<Spot> spots )
	{
		var outcome = DragFill.Settle( course, spots, bench.RiderBodies );
		planner.Show( new( spots.Select( spot => spot.Piece ).ToArray(), outcome.Change, outcome.Problem ), i => outcome.CanStand[i] ? GhostLook.Valid : GhostLook.Invalid );
	}
}
