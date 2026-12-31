namespace Overshoot;

public sealed partial class Builder
{
	const float RecheckSeconds = .25f;
	const int FineTurnsPerCircle = 24, FastFineTurns = 3;
	const float MinDragApproach = .01f;

	readonly record struct PlanKey( Vector3 Point, Vector3 Normal, int PieceId, Hand Hand, int Revision, bool Copying = false, DragCount DragCount = default );

	sealed record Plan( Piece[] Pieces, Change Change, string Problem );

	Plan plan;
	PlanKey planKey;
	TimeUntil recheckDue;
	bool dragging;
	Spot dragStart;
	Vector3 dragStartPoint;
	DragCount dragCount;

	void PlaceUpdate()
	{
		var info = PieceInfo.Of( hand.Kind );
		if ( dragging )
		{
			if ( BuildView.AcceptsClicks ) StretchDrag();
		}
		else
		{
			if ( Input.Pressed( "Duplicate" ) && HoveredPieceId() is int hovered )
			{
				Take( EditToolKey );
				PickUp( new[] { hovered }, copy: true );
				return;
			}
			if ( Input.Pressed( "Delete" ) ) RemoveAimed();
			if ( Input.Pressed( "Rotate" ) ) RotateHand( info.IsStructure );
			PreviewAimedSpot( info.IsStructure );
			if ( Clicked && plan != null )
			{
				dragging = true;
				dragCount = default;
			}
		}
		if ( dragging && !Input.Down( "Attack1" ) ) FinishDrag();

		bool canDragLine = !info.IsProp && info.Kind != PieceKind.BankedTurn;
		Hint = dragging && Count > 1 ? $"{Count} parts"
			: plan?.Problem ?? lessons.Tips( (BuildLessons.Rotate, "R  Rotate"), (BuildLessons.Line, canDragLine ? "Drag for a line" : "") );
	}

	void PreviewAimedSpot( bool onBuildingGrid )
	{
		var aim = AimForPlacing( Placing.AimFilter( hand.Kind ), onBuildingGrid );
		if ( onBuildingGrid ) previews.ShowGrid( course, aim );
		else previews.HideGrid();
		if ( !aim.Hit )
		{
			ForgetPlan();
			previews.HideGhosts();
			return;
		}
		var key = KeyFor( aim );
		if ( key == planKey && !recheckDue ) return;
		var spot = Placing.At( course, aim, hand );
		bool alreadyPlanned = plan?.Pieces.Length == 1 && plan.Pieces[0] == spot.Piece && planKey.Revision == key.Revision && !recheckDue;
		planKey = key;
		dragStart = spot;
		dragStartPoint = aim.Point;
		if ( !alreadyPlanned ) PlanSpots( new() { spot } );
	}

	void StretchDrag()
	{
		var eye = Eye;
		var first = dragStart.Piece;
		var up = first.Info.IsPad ? first.Rotation.Up : Vector3.Up;
		float approach = Vector3.Dot( eye.Forward, up ), gap = Vector3.Dot( dragStartPoint - eye.Position, up );
		bool aimedAtPlane = MathF.Abs( approach ) > MinDragApproach && gap / approach > 0;
		if ( aimedAtPlane )
			dragCount = DragFill.Count( first, eye.Position + eye.Forward * MathF.Min( gap / approach, BuildView.Reach ) - dragStartPoint );
		var key = planKey with { DragCount = dragCount, Revision = course.Revision };
		if ( key == planKey ) return;
		planKey = key;
		PlanDrag();
		Count = plan.Pieces.Length;
	}

	void FinishDrag()
	{
		bool releasedOverPanel = !BuildView.AcceptsClicks;
		if ( releasedOverPanel )
		{
			LetGo();
			return;
		}
		dragging = false;
		Count = 0;
		// Someone may have stepped into the line since it was last looked at.
		PlanDrag();
		if ( plan.Change != null )
		{
			if ( TrySubmit( plan.Change ) && plan.Pieces.Length > 1 ) lessons.Practise( BuildLessons.Line );
		}
		else if ( plan.Problem != null ) session.Notify( plan.Problem );
		planKey = default;
	}

	void PlanDrag() => PlanSpots( DragFill.Spots( course, dragStart, dragCount ) );

	void PlanSpots( List<Spot> spots )
	{
		recheckDue = RecheckSeconds;
		var outcome = DragFill.Settle( course, spots, RiderBodies );
		plan = new( spots.Select( spot => spot.Piece ).ToArray(), outcome.Change, outcome.Problem );
		previews.ShowGhosts( plan.Pieces, i => outcome.CanStand[i] ? GhostLook.Valid : GhostLook.Invalid );
	}

	void ForgetPlan()
	{
		plan = null;
		planKey = default;
	}

	PlanKey KeyFor( Aim aim, bool copying = false )
	{
		var wholeUnits = new Vector3( MathF.Round( aim.Point.x ), MathF.Round( aim.Point.y ), MathF.Round( aim.Point.z ) );
		return new( wholeUnits, aim.Normal, aim.PieceId, hand, course.Revision, copying );
	}

	void RotateHand( bool onBuildingGrid )
	{
		lessons.Practise( BuildLessons.Rotate );
		bool running = Input.Down( "Run" );
		hand = onBuildingGrid
			? hand with { QuarterTurns = Placing.WrapQuarter( hand.QuarterTurns + (running ? -1 : 1) ) }
			: hand with { FineTurns = (hand.FineTurns + (running ? FastFineTurns : 1)) % FineTurnsPerCircle };
	}
}
