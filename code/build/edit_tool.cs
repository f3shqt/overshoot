namespace Overshoot;

internal sealed class EditTool( Workbench bench ) : BuildTool( bench )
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

	public override bool InGesture => boxing;
	public bool IsCarrying => carried != null;
	public bool HoldsParts => IsCarrying || selected.Count > 0;
	public IReadOnlyCollection<int> HeldIds => carriedIds ?? (IReadOnlyCollection<int>)selected;

	public override void Update()
	{
		ForgetPartsOthersChanged();
		if ( IsCarrying )
		{
			Carry();
			return;
		}

		var hovered = Eye.HoveredPieceId();
		bool aimedAtRock = hovered == null && Eye.AimedRock() != null;
		var highlighted = new HashSet<int>( selected );
		if ( hovered is int hoveredId ) highlighted.UnionWith( Course.WithMounted( new[] { hoveredId } ).Select( piece => piece.Id ) );

		if ( boxing )
		{
			if ( Eye.AcceptsClicks || !Input.Down( "Attack1" ) ) UpdateBox( highlighted );
		}
		else if ( Eye.Clicked )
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
		Bench.Count = selected.Count;
		if ( boxing && boxIsStretched ) Bench.Hint = $"{highlighted.Count} parts";
		else if ( aimedAtRock ) Bench.Hint = Bench.Lessons.Tips( (BuildLessons.ClearRock, "X  Clear rock") );
		else Bench.Hint = SelectionHint( hovered != null );
	}

	protected override void EndGesture() => boxing = false;

	public override void LetGo()
	{
		carried = null;
		carriedIds = null;
		selected.Clear();
		base.LetGo();
	}

	void ForgetPartsOthersChanged()
	{
		selected.RemoveWhere( id => Course.Find( id ) == null );
		if ( carried == null || carried.All( piece => Course.Find( piece.Id ) == piece ) ) return;
		LetGo();
		Bench.Session.Notify( "Someone changed that first" );
	}

	string SelectionHint( bool hoversPiece )
	{
		if ( selected.Count == 0 && !hoversPiece ) return Bench.Lessons.Tips( (BuildLessons.Select, "Shift + drag  Select several") );
		var tips = Bench.Lessons.Tips( (BuildLessons.Move, "Click  Move"), (BuildLessons.Copy, "C  Copy"), (BuildLessons.Remove, "X  Remove") );
		return selected.Count > 1 ? HintMemory.Join( $"{selected.Count} parts", tips ) : tips;
	}

	void RemoveSelectedOrAimed()
	{
		if ( selected.Count == 0 )
		{
			Bench.RemoveAimed();
			return;
		}
		Bench.Remove( selected );
		selected.Clear();
	}

	public void PickUp( IEnumerable<int> ids, bool copy )
	{
		var parts = Course.WithMounted( ids ).ToArray();
		if ( parts.Length == 0 ) return;
		if ( parts.Length > Change.MaxPieces )
		{
			Bench.Session.Notify( "Too many pieces at once" );
			return;
		}
		selected.Clear();
		carried = parts;
		carriedIds = parts.Select( part => part.Id ).ToArray();
		copying = copy;
		Bench.Lessons.Practise( copy ? BuildLessons.Copy : BuildLessons.Move );
		Planner.Forget();
		Planner.Hand = Editing.FindRoot( parts ) is Piece root ? Editing.HandHolding( root ) : new( PieceKind.Block );
	}

	void StartBox( int? hovered )
	{
		var aim = Eye.CastForPlacing( piece => piece.Info.IsStructure, useWorkPlane: false );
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
				inside = Editing.IdsInRectangle( Course, start, end );
				highlighted.UnionWith( inside );
				Bench.Previews.ShowSelectionBox( start, end, (start - Eye.Ray.Position).Length );
			}
		}
		if ( Input.Down( "Attack1" ) ) return;
		boxing = false;
		Bench.Previews.HideOutline();
		Bench.Lessons.Practise( BuildLessons.Select );
		if ( boxIsStretched ) SelectAll( inside );
		else if ( boxStartPieceId is int clicked ) ToggleSelected( clicked );
	}

	Vector3 BoxEnd( Vector3 start )
	{
		var eye = Eye.Ray;
		if ( MathF.Abs( eye.Forward.z ) <= MinBoxLook ) return start;
		float distance = (start.z - eye.Position.z) / eye.Forward.z;
		return distance > 0 ? eye.Position + eye.Forward * MathF.Min( distance, Eye.Reach ) : start;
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

	void NotifySelectionFull() => Bench.Session.Notify( $"{Editing.MaxSelected} parts is the most at once" );

	void Carry()
	{
		var root = Editing.FindRoot( carried );
		bool turnsOnGrid = root?.Info.IsStructure != false;
		if ( Input.Pressed( "Rotate" ) ) Planner.RotateHand( turnsOnGrid );
		if ( Input.Pressed( "Duplicate" ) )
		{
			copying = true;
			Planner.PlanAgain();
		}
		if ( Input.Pressed( "Delete" ) )
		{
			if ( !copying ) Bench.Remove( carriedIds );
			LetGo();
			return;
		}
		CourseView.Current?.Highlight( copying ? null : carriedIds );
		Bench.Count = carried.Length;
		PreviewCarried( root );
		if ( Eye.Clicked && Planner.Plan != null ) PutDownCarried();
		else Bench.Hint = Planner.Plan?.Problem ?? Bench.Lessons.Tips( (BuildLessons.Rotate, "R  Rotate") );
	}

	void PreviewCarried( Piece? root )
	{
		var ignoredIds = copying ? null : carriedIds.ToHashSet();
		bool hasStructure = carried.Any( piece => piece.Info.IsStructure );
		var aim = Eye.CastForPlacing( Placing.AimFilter( root?.Kind ?? PieceKind.Block, ignoredIds ), root?.Info.IsStructure ?? hasStructure );
		if ( hasStructure ) Bench.Previews.ShowGrid( Course, aim );
		if ( !aim.Hit )
		{
			Planner.ForgetAndHide();
			return;
		}
		var key = Planner.KeyFor( aim, copying );
		bool recheck = Planner.RecheckDue && carried.Length <= MaxRecheckedParts;
		if ( key == Planner.Key && !recheck ) return;
		var placement = Editing.Place( Course, carried, aim, Planner.Hand, ignoredIds );
		bool alreadyPlanned = Planner.AlreadyShows( key, placement.Pieces );
		if ( !alreadyPlanned ) PlanCarried( placement );
		Planner.Key = key;
	}

	void PlanCarried( CarriedPlacement placement )
	{
		var change = copying ? Editing.Copy( placement.Pieces ) : Editing.Move( carried, placement.Pieces );
		var problem = placement.Problem ?? Course.FindProblem( change, Bench.RiderBodies );
		Planner.Show( new( placement.Pieces, problem == null ? change : null, problem ),
			_ => problem == null ? GhostLook.Selected : GhostLook.Invalid );
	}

	void PutDownCarried()
	{
		bool unmoved = !copying && Planner.Plan.Pieces.SequenceEqual( carried );
		if ( Planner.Plan.Change == null ) Bench.Session.Notify( Planner.Plan.Problem );
		else if ( unmoved ) LetGo();
		else if ( Bench.TrySubmit( Planner.Plan.Change ) )
		{
			Planner.PlanAgain();
			bool staysInHand = copying;
			if ( !staysInHand ) LetGo();
		}
	}
}
