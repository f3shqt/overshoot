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

		var hovered = HoveredPieceId();
		bool aimedAtRock = hovered == null && AimedRock() != null;
		var highlighted = new HashSet<int>( selected );
		if ( hovered is int hoveredId ) highlighted.UnionWith( course.WithMounted( new[] { hoveredId } ).Select( piece => piece.Id ) );

		if ( boxing )
		{
			if ( BuildView.AcceptsClicks || !Input.Down( "Attack1" ) ) UpdateBox( highlighted );
		}
		else if ( Clicked )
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
		Count = selected.Count;
		if ( boxing && boxIsStretched ) Hint = $"{highlighted.Count} parts";
		else if ( aimedAtRock ) Hint = lessons.Tips( (BuildLessons.ClearRock, "X  Clear rock") );
		else Hint = SelectionHint( hovered != null );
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
		if ( selected.Count == 0 && !hoversPiece ) return lessons.Tips( (BuildLessons.Select, "Shift + drag  Select several") );
		var tips = lessons.Tips( (BuildLessons.Move, "Click  Move"), (BuildLessons.Copy, "C  Copy"), (BuildLessons.Remove, "X  Remove") );
		return selected.Count > 1 ? HintMemory.Join( $"{selected.Count} parts", tips ) : tips;
	}

	void RemoveSelectedOrAimed()
	{
		if ( selected.Count == 0 )
		{
			RemoveAimed();
			return;
		}
		Remove( selected );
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
		lessons.Practise( copy ? BuildLessons.Copy : BuildLessons.Move );
		ForgetPlan();
		hand = Editing.FindRoot( parts ) is Piece root ? Editing.HandHolding( root ) : new( PieceKind.Block );
	}

	void StartBox( int? hovered )
	{
		var aim = AimForPlacing( piece => piece.Info.IsStructure, useWorkPlane: false );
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
				previews.ShowSelectionBox( start, end, (start - Eye.Position).Length );
			}
		}
		if ( Input.Down( "Attack1" ) ) return;
		boxing = false;
		previews.HideOutline();
		lessons.Practise( BuildLessons.Select );
		if ( boxIsStretched ) SelectAll( inside );
		else if ( boxStartPieceId is int clicked ) ToggleSelected( clicked );
	}

	Vector3 BoxEnd( Vector3 start )
	{
		var eye = Eye;
		if ( MathF.Abs( eye.Forward.z ) <= MinBoxLook ) return start;
		float distance = (start.z - eye.Position.z) / eye.Forward.z;
		return distance > 0 ? eye.Position + eye.Forward * MathF.Min( distance, BuildView.Reach ) : start;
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
		if ( Input.Pressed( "Rotate" ) ) RotateHand( turnsOnGrid );
		if ( Input.Pressed( "Duplicate" ) )
		{
			copying = true;
			planKey = default;
		}
		if ( Input.Pressed( "Delete" ) )
		{
			if ( !copying ) Remove( carriedIds );
			LetGo();
			return;
		}
		CourseView.Current?.Highlight( copying ? null : carriedIds );
		Count = carried.Length;
		PreviewCarried( root );
		if ( Clicked && plan != null ) PutDownCarried();
		else Hint = plan?.Problem ?? lessons.Tips( (BuildLessons.Rotate, "R  Rotate") );
	}

	void PreviewCarried( Piece? root )
	{
		var ignoredIds = copying ? null : carriedIds.ToHashSet();
		bool hasStructure = carried.Any( piece => piece.Info.IsStructure );
		var aim = AimForPlacing( Placing.AimFilter( root?.Kind ?? PieceKind.Block, ignoredIds ), root?.Info.IsStructure ?? hasStructure );
		if ( hasStructure ) previews.ShowGrid( course, aim );
		if ( !aim.Hit )
		{
			ForgetPlan();
			previews.HideGhosts();
			return;
		}
		var key = KeyFor( aim, copying );
		bool recheck = recheckDue && carried.Length <= MaxRecheckedParts;
		if ( key == planKey && !recheck ) return;
		var placement = Editing.Place( course, carried, aim, hand, ignoredIds );
		bool alreadyPlanned = plan != null && !recheckDue && planKey.Revision == key.Revision && planKey.Copying == key.Copying && plan.Pieces.SequenceEqual( placement.Pieces );
		if ( !alreadyPlanned ) PlanCarried( placement );
		planKey = key;
	}

	void PlanCarried( CarriedPlacement placement )
	{
		recheckDue = RecheckSeconds;
		var change = copying ? Editing.Copy( placement.Pieces ) : Editing.Move( carried, placement.Pieces );
		var problem = placement.Problem ?? course.FindProblem( change, RiderBodies );
		plan = new( placement.Pieces, problem == null ? change : null, problem );
		previews.ShowGhosts( plan.Pieces, _ => problem == null ? GhostLook.Selected : GhostLook.Invalid );
	}

	void PutDownCarried()
	{
		bool unmoved = !copying && plan.Pieces.SequenceEqual( carried );
		if ( plan.Change == null ) session.Notify( plan.Problem );
		else if ( unmoved ) LetGo();
		else if ( TrySubmit( plan.Change ) )
		{
			planKey = default;
			bool staysInHand = copying;
			if ( !staysInHand ) LetGo();
		}
	}
}
