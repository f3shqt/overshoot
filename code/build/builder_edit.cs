namespace Overshoot;

public sealed partial class Builder
{
	const float MinBoxSize = 40, MinBoxLook = .01f;
	const int MaxRecheckedParts = 16;

	readonly HashSet<int> selected = new();
	Piece[] carried;
	int[] carriedIds;
	bool copying;

	bool boxing, boxIsStretched;
	int? boxStartPieceId;
	Vector3? boxStart;

	void EditUpdate()
	{
		ForgetPartsOthersChanged();
		if ( carried != null )
		{
			Carry();
			return;
		}

		var hovered = bench.Eye.HoveredPieceId();
		bool aimedAtRock = hovered == null && bench.Eye.AimedRock() != null;
		var highlighted = new HashSet<int>( selected );
		if ( hovered is int hoveredId ) highlighted.UnionWith( course.WithMounted( new[] { hoveredId } ).Select( piece => piece.Id ) );

		if ( boxing )
		{
			if ( bench.Eye.AcceptsClicks || !Input.Down( "Attack1" ) ) UpdateBox( highlighted );
		}
		else if ( bench.Eye.Clicked )
		{
			if ( Input.Down( "Run" ) ) StartBox( hovered );
			else if ( hovered is int clicked )
			{
				PickUp( selected.Contains( clicked ) ? selected.ToArray() : new[] { clicked }, copy: false );
				return;
			}
			else selected.Clear();
		}
		else if ( Input.Pressed( "Duplicate" ) && (selected.Count > 0 || hovered != null) )
		{
			PickUp( selected.Count > 0 ? selected.ToArray() : new[] { hovered.Value }, copy: true );
			return;
		}
		else if ( Input.Pressed( "Delete" ) ) RemoveSelectedOrAimed();

		CourseView.Current?.Highlight( highlighted );
		bench.Count = selected.Count;
		if ( boxing && boxIsStretched ) bench.Hint = $"{highlighted.Count} parts";
		else if ( aimedAtRock ) bench.Hint = bench.Lessons.Tips( (BuildLessons.ClearRock, "X  Clear rock") );
		else bench.Hint = SelectionHint( hovered != null );
	}

	void ForgetPartsOthersChanged()
	{
		selected.RemoveWhere( id => course.Find( id ) == null );
		if ( carried == null || carried.All( piece => course.Find( piece.Id ) == piece ) ) return;
		LetGo();
		session.Notify( "Someone changed that first" );
	}

	string SelectionHint( bool hoversPiece )
	{
		if ( selected.Count == 0 && !hoversPiece ) return bench.Lessons.Tips( (BuildLessons.Select, "Shift + drag  Select several") );
		var tips = bench.Lessons.Tips( (BuildLessons.Move, "Click  Move"), (BuildLessons.Copy, "C  Copy"), (BuildLessons.Remove, "X  Remove") );
		return selected.Count > 1 ? HintMemory.Join( $"{selected.Count} parts", tips ) : tips;
	}

	void RemoveSelectedOrAimed()
	{
		if ( selected.Count == 0 )
		{
			bench.RemoveAimed();
			return;
		}
		bench.Remove( selected );
		selected.Clear();
	}

	void PickUp( IEnumerable<int> ids, bool copy )
	{
		var parts = course.WithMounted( ids ).ToArray();
		if ( parts.Length == 0 ) return;
		if ( parts.Length > Change.MaxPieces )
		{
			session.Notify( "Too many pieces at once" );
			return;
		}
		selected.Clear();
		carried = parts;
		carriedIds = parts.Select( part => part.Id ).ToArray();
		copying = copy;
		bench.Lessons.Practise( copy ? BuildLessons.Copy : BuildLessons.Move );
		planner.Forget();
		planner.Hand = Editing.FindRoot( parts ) is Piece root ? Editing.HandHolding( root ) : new( PieceKind.Block );
	}

	void StartBox( int? hovered )
	{
		var aim = bench.Eye.CastForPlacing( piece => piece.Info.IsStructure, useWorkPlane: false );
		boxing = true;
		boxIsStretched = false;
		boxStartPieceId = hovered;
		boxStart = aim.Hit ? aim.Point : null;
	}

	void UpdateBox( HashSet<int> highlighted )
	{
		var inside = new List<int>();
		if ( boxStart is Vector3 start )
		{
			var end = BoxEnd( start );
			boxIsStretched |= (end - start).Length > MinBoxSize;
			if ( boxIsStretched )
			{
				inside = Editing.IdsInRectangle( course, start, end );
				highlighted.UnionWith( inside );
				bench.Previews.ShowSelectionBox( start, end, (start - bench.Eye.Ray.Position).Length );
			}
		}
		if ( Input.Down( "Attack1" ) ) return;
		boxing = false;
		bench.Previews.HideOutline();
		bench.Lessons.Practise( BuildLessons.Select );
		if ( boxIsStretched ) SelectAll( inside );
		else if ( boxStartPieceId is int clicked ) ToggleSelected( clicked );
	}

	Vector3 BoxEnd( Vector3 start )
	{
		var eye = bench.Eye.Ray;
		if ( MathF.Abs( eye.Forward.z ) <= MinBoxLook ) return start;
		float distance = (start.z - eye.Position.z) / eye.Forward.z;
		return distance > 0 ? eye.Position + eye.Forward * MathF.Min( distance, bench.Eye.Reach ) : start;
	}

	void SelectAll( List<int> ids )
	{
		foreach ( int id in ids )
			if ( selected.Count < Editing.MaxSelected ) selected.Add( id );
		if ( ids.Count >= Editing.MaxSelected ) NotifySelectionFull();
	}

	void ToggleSelected( int id )
	{
		if ( selected.Remove( id ) ) return;
		if ( selected.Count < Editing.MaxSelected ) selected.Add( id );
		else NotifySelectionFull();
	}

	void NotifySelectionFull() => session.Notify( $"{Editing.MaxSelected} parts is the most at once" );

	void Carry()
	{
		var root = Editing.FindRoot( carried );
		bool turnsOnGrid = root?.Info.IsStructure != false;
		if ( Input.Pressed( "Rotate" ) ) planner.RotateHand( turnsOnGrid );
		if ( Input.Pressed( "Duplicate" ) )
		{
			copying = true;
			planner.PlanAgain();
		}
		if ( Input.Pressed( "Delete" ) )
		{
			if ( !copying ) bench.Remove( carriedIds );
			LetGo();
			return;
		}
		CourseView.Current?.Highlight( copying ? null : carriedIds );
		bench.Count = carried.Length;
		PreviewCarried( root );
		if ( bench.Eye.Clicked && planner.Plan != null ) PutDownCarried();
		else bench.Hint = planner.Plan?.Problem ?? bench.Lessons.Tips( (BuildLessons.Rotate, "R  Rotate") );
	}

	void PreviewCarried( Piece? root )
	{
		var ignoredIds = copying ? null : carriedIds.ToHashSet();
		bool hasStructure = carried.Any( piece => piece.Info.IsStructure );
		var aim = bench.Eye.CastForPlacing( Placing.AimFilter( root?.Kind ?? PieceKind.Block, ignoredIds ), root?.Info.IsStructure ?? hasStructure );
		if ( hasStructure ) bench.Previews.ShowGrid( course, aim );
		if ( !aim.Hit )
		{
			planner.ForgetAndHide();
			return;
		}
		var key = planner.KeyFor( aim, copying );
		bool recheck = planner.RecheckDue && carried.Length <= MaxRecheckedParts;
		if ( key == planner.Key && !recheck ) return;
		var placement = Editing.Place( course, carried, aim, planner.Hand, ignoredIds );
		bool alreadyPlanned = planner.AlreadyShows( key, placement.Pieces );
		if ( !alreadyPlanned ) PlanCarried( placement );
		planner.Key = key;
	}

	void PlanCarried( CarriedPlacement placement )
	{
		var change = copying ? Editing.Copy( placement.Pieces ) : Editing.Move( carried, placement.Pieces );
		var problem = placement.Problem ?? course.FindProblem( change, bench.RiderBodies );
		planner.Show( new( placement.Pieces, problem == null ? change : null, problem ), _ => problem == null ? GhostLook.Selected : GhostLook.Invalid );
	}

	void PutDownCarried()
	{
		bool unmoved = !copying && planner.Plan.Pieces.SequenceEqual( carried );
		if ( planner.Plan.Change == null ) session.Notify( planner.Plan.Problem );
		else if ( unmoved ) LetGo();
		else if ( bench.TrySubmit( planner.Plan.Change ) )
		{
			planner.PlanAgain();
			bool staysInHand = copying;
			if ( !staysInHand ) LetGo();
		}
	}
}
