namespace Overshoot;

/// <summary>The remote: click a part to change it, drag to move it, or switch it over to delete. Also selects, copies
/// and clears rocks.</summary>
public sealed partial class Builder
{
	readonly HashSet<int> selected = new();
	Piece[] carriedParts;
	int[] carriedIds;
	Piece[] carried
	{
		get => carriedParts;
		set { carriedParts = value; carriedIds = value?.Select( p => p.Id ).ToArray(); }
	}
	bool copying, boxing, boxed;
	/// <summary>The part the button went down on, and where the crosshair was then.</summary>
	int grabbed;
	Vector3 grabLook;
	/// <summary>The set hangs from a button that is still held, and is put down when it is let go.</summary>
	bool dragCarry;
	/// <summary>How far the aim may wander before a click becomes a drag.</summary>
	const float DragTurn = .03f;
	int boxPiece;
	Vector3 boxFrom;

	/// <summary>The part under the crosshair, plates and props included.</summary>
	int Hovered()
	{
		var eye = Eye;
		var aim = PointedAt( eye );
		if ( AimedRock( out _, out float distance ) >= 0 && (!aim.Hit || distance < aim.Distance) ) return 0;
		return aim.Piece;
	}

	/// <summary>Whatever is in sight. A zone only counts where nothing else is, because it often covers a whole course.</summary>
	Aim PointedAt( Ray eye )
	{
		var aim = Aiming.Cast( course, eye.Position, eye.Forward, BuildView.Reach, p => !p.Info.Zone );
		if ( aim.Piece != 0 || !ZoneBody.Visible ) return aim;
		var zone = Aiming.Cast( course, eye.Position, eye.Forward, BuildView.Reach );
		return zone.Piece != 0 ? zone : aim;
	}

	SceneTraceResult Traced()
	{
		var eye = Eye;
		return Scene.Trace.Ray( eye.Position, eye.Position + eye.Forward * BuildView.Reach ).IgnoreGameObjectHierarchy( session.Local.GameObject ).Run();
	}

	/// <summary>Index of the removable preset rock under the crosshair, or -1.</summary>
	int AimedRock( out Vector3 where, out float distance )
	{
		var hit = Traced();
		where = hit.EndPosition;
		distance = hit.Distance;
		if ( !hit.Hit || !hit.GameObject.IsValid() ) return -1;
		int i = hit.GameObject.Components.GetInAncestorsOrSelf<SceneryTag>()?.Index ?? -1;
		return (uint)i < course.Preset.Scenery.Count && course.Preset.Scenery[i].Removable && !course.HiddenScenery.Contains( i ) ? i : -1;
	}

	void RemoveAimed()
	{
		int rock = AimedRock( out _, out float distance );
		if ( rock >= 0 )
		{
			var aim = PointedAt( Eye );
			if ( !aim.Hit || aim.Piece == 0 || distance < aim.Distance ) { if ( Send( new Change { Hidden = new[] { rock } } ) ) Learn( "rock" ); return; }
		}
		if ( Hovered() is var id and not 0 ) Remove( new[] { id } );
	}

	void Remove( IEnumerable<int> ids )
	{
		if ( Send( Editing.Remove( course, ids ) ) ) Learn( "remove" );
	}

	void PickUp( IEnumerable<int> ids, bool copy )
	{
		var parts = course.WithMounted( ids ).ToArray();
		if ( parts.Length == 0 ) return;
		if ( parts.Length > Change.MaxPieces ) { session.Notify( $"{Change.MaxPieces} parts is the most you can move at once" ); return; }
		selected.Clear();
		carried = parts;
		Learn( copy ? "copy" : "move" );
		copying = copy;
		plan = null;
		planKey = default;
		hand = Editing.Root( parts ) is Piece root ? Editing.Holding( root ) : new( PieceKind.Block );
	}

	void SwitchMode()
	{
		Deleting = !Deleting;
		selected.Clear();
	}

	int[] SelectionWith( int id ) => selected.Contains( id ) ? selected.ToArray() : new[] { id };

	/// <summary>A click opens the panel. Pulling the crosshair away with the button down moves the part.</summary>
	void Grab()
	{
		if ( course.Find( grabbed ) == null ) { grabbed = 0; return; }
		var parts = SelectionWith( grabbed );
		if ( !Input.Down( "Attack1" ) )
		{
			grabbed = 0;
			OpenPanel( parts );
		}
		else if ( (Eye.Forward - grabLook).Length > DragTurn )
		{
			grabbed = 0;
			PickUp( parts, false );
			dragCarry = carried != null;
			Learn( "drag" );
		}
	}

	void DeleteAimed( int over )
	{
		if ( over == 0 ) { RemoveAimed(); return; }
		Learn( "delete" );
		Remove( SelectionWith( over ) );
		selected.Clear();
	}

	void EditUpdate()
	{
		// Someone may take a part away while it is selected or carried.
		selected.RemoveWhere( id => course.Find( id ) == null );
		if ( carried != null && !carried.All( p => course.Find( p.Id ) == p ) )
		{
			Drop();
			session.Notify( "Someone changed that first" );
		}
		if ( carried != null ) { Carry(); return; }
		if ( grabbed != 0 ) { Grab(); return; }

		LinkUpdate();
		int over = Hovered();
		int rock = over == 0 ? AimedRock( out _, out _ ) : -1;
		var marks = new HashSet<int>( selected );
		if ( over != 0 ) marks.UnionWith( course.WithMounted( new[] { over } ).Select( p => p.Id ) );

		if ( boxing )
		{
			if ( BuildView.Free || !Input.Down( "Attack1" ) ) Box( marks );
		}
		else if ( Click )
		{
			if ( Input.Down( "Run" ) )
			{
				var aim = Aimed( p => p.Info.Structure );
				boxing = true;
				boxed = false;
				boxPiece = over;
				boxFrom = aim.Hit ? aim.Point : new Vector3( float.NaN );
			}
			else if ( Deleting ) DeleteAimed( over );
			else if ( over == 0 ) selected.Clear();
			else
			{
				grabbed = over;
				grabLook = Eye.Forward;
			}
		}
		else if ( Input.Pressed( "Duplicate" ) && (selected.Count > 0 || over != 0) )
		{
			PickUp( selected.Count > 0 ? selected.ToArray() : new[] { over }, true );
			return;
		}
		else if ( Input.Pressed( "Delete" ) )
		{
			if ( selected.Count > 0 ) { Remove( selected ); selected.Clear(); }
			else RemoveAimed();
		}

		CourseView.Current?.Highlight( marks, Deleting ? GhostLook.Invalid : GhostLook.Selected );
		Count = selected.Count;
		if ( boxed && boxing ) Hint = $"{marks.Count} parts";
		else if ( linkFrom != 0 ) Hint = FlagTip( over );
		else if ( rock >= 0 ) Hint = Tips( ("rock", Deleting ? "Click  Clear rock" : "X  Clear rock") );
		else
		{
			// Always there, so nobody has to remember how to delete.
			var mode = Deleting ? "Right click to edit" : "Right click to delete";
			var tips = selected.Count + over == 0 ? Join( Tips( ("select", "Shift + drag  Select several") ), mode )
				: Deleting ? Join( Tips( ("delete", "Click  Delete") ), mode )
				: Join( FlagTip( over ), Tips( ("change", "Click  Change"), ("drag", "Drag  Move"), ("copy", "C  Copy") ), mode );
			Hint = selected.Count > 1 ? Join( $"{selected.Count} parts", tips ) : tips;
		}
	}

	/// <summary>Shift held down: a click toggles one part, a drag takes everything in the rectangle.</summary>
	void Box( HashSet<int> marks )
	{
		var eye = Eye;
		var look = eye.Forward;
		var to = boxFrom;
		if ( boxFrom.IsFinite && MathF.Abs( look.z ) > .01f && (boxFrom.z - eye.Position.z) / look.z is > 0 and var t )
			to = eye.Position + look * MathF.Min( t, BuildView.Reach );
		boxed |= boxFrom.IsFinite && (to - boxFrom).Length > 40;
		var inside = boxed ? Editing.Range( course, boxFrom, to ) : new List<int>();
		if ( boxed )
		{
			marks.UnionWith( inside );
			if ( !ring.IsValid() ) ring = Sketch.On( Previews, "Brush" );
			ring.Begin();
			var a = boxFrom + Vector3.Up * 2;
			var c = to.WithZ( a.z );
			var b = new Vector3( c.x, a.y, a.z );
			var d = new Vector3( a.x, c.y, a.z );
			foreach ( var (p, q) in new[] { (a, b), (b, c), (c, d), (d, a) } ) ring.Line( p, q, Width( 1.2f, (boxFrom - eye.Position).Length ) );
			ring.End( new Color( 1, .74f, .28f, .9f ) );
		}
		if ( Input.Down( "Attack1" ) ) return;
		boxing = false;
		ring?.Hide();
		Learn( "select" );
		if ( boxed )
		{
			foreach ( int id in inside )
				if ( selected.Count < Editing.Limit ) selected.Add( id );
			if ( inside.Count >= Editing.Limit ) session.Notify( $"{Editing.Limit} parts is the most at once" );
		}
		else if ( boxPiece != 0 && !selected.Remove( boxPiece ) )
		{
			if ( selected.Count < Editing.Limit ) selected.Add( boxPiece );
			else session.Notify( $"{Editing.Limit} parts is the most at once" );
		}
	}

	void Carry()
	{
		var root = Editing.Root( carried );
		if ( Input.Pressed( "Rotate" ) ) Rotate( root?.Info.OnGrid != false );
		if ( Input.Pressed( "Duplicate" ) ) { copying = true; planKey = default; }
		if ( Input.Pressed( "Delete" ) )
		{
			if ( !copying ) Remove( carried.Select( p => p.Id ).ToArray() );
			Drop();
			return;
		}
		CourseView.Current?.Highlight( copying ? null : carried.Select( p => p.Id ) );
		Count = carried.Length;

		var skip = copying ? null : carried.Select( p => p.Id ).ToHashSet();
		var aim = Aimed( Placing.Targets( root?.Kind ?? PieceKind.Block, skip ), root?.Info.OnGrid ?? carried.Any( p => p.Info.OnGrid ) );
		if ( carried.Any( p => p.Info.OnGrid ) ) ShowGrid( aim );
		if ( !aim.Hit )
		{
			plan = null;
			planKey = default;
			HideGhosts();
		}
		else
		{
			var key = new PlanKey( Rounded( aim.Point ), aim.Normal, aim.Piece, hand, course.Revision, copying ? 1 : 0, 0 );
			if ( key != planKey || recheck && carried.Length <= 16 )
			{
				var placed = Editing.Place( course, carried, aim, hand, copying, out var problem );
				if ( plan == null || recheck || planKey.Revision != key.Revision || planKey.X != key.X || !plan.Pieces.SequenceEqual( placed ) )
				{
					recheck = .25f;
					var change = Editing.Stamp( carried, placed, copying );
					problem ??= course.Check( change, session.Bodies().ToArray() );
					plan = new() { Pieces = placed, Change = problem == null ? change : null, Problem = problem };
					ShowGhosts( placed, _ => problem == null ? GhostLook.Selected : GhostLook.Invalid );
				}
				planKey = key;
			}
		}
		if ( dragCarry && !Input.Down( "Attack1" ) )
		{
			dragCarry = false;
			if ( plan?.Problem != null ) session.Notify( plan.Problem );
			else if ( plan?.Change != null && !plan.Pieces.SequenceEqual( carried ) ) Send( plan.Change );
			Drop();
			return;
		}
		if ( Click && plan != null )
		{
			if ( plan.Change == null ) session.Notify( plan.Problem );
			else if ( !copying && plan.Pieces.SequenceEqual( carried ) ) Drop();
			else if ( Send( plan.Change ) )
			{
				// A copy stays in hand for the next stamp. A moved set is put down.
				planKey = default;
				if ( !copying ) Drop();
			}
			return;
		}
		Hint = plan?.Problem ?? Tips( ("rotate", "R  Rotate") );
	}
}
