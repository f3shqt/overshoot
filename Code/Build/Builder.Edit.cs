namespace Overshoot;

/// <summary>The edit tool: pick up, select, turn, copy and remove finished parts, and clear rocks.</summary>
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
	int boxPiece;
	Vector3 boxFrom;

	/// <summary>The part under the crosshair, plates and props included. A buggy is found where it stands now.</summary>
	int Hovered()
	{
		var eye = Eye;
		var aim = Aiming.Cast( course, eye.Position, eye.Forward, BuildView.Reach, p => p.Kind != PieceKind.Buggy );
		var hit = Traced();
		if ( hit.Hit && hit.GameObject.IsValid() && hit.GameObject.Components.GetInAncestorsOrSelf<Buggy>() is { } buggy && (!aim.Hit || hit.Distance < aim.Distance) )
			return course.Find( buggy.PieceId ) != null ? buggy.PieceId : 0;
		if ( AimedRock( out _, out float distance ) >= 0 && (!aim.Hit || distance < aim.Distance) ) return 0;
		return aim.Piece;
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
			var eye = Eye;
			var aim = Aiming.Cast( course, eye.Position, eye.Forward, BuildView.Reach );
			if ( !aim.Hit || aim.Piece == 0 || distance < aim.Distance ) { if ( Send( new Change { Hidden = new[] { rock } } ) ) Learn( "rock" ); return; }
		}
		if ( Hovered() is var id and not 0 ) Remove( new[] { id } );
	}

	void Remove( IEnumerable<int> ids )
	{
		var change = Editing.Remove( course, ids );
		if ( change.Removed.Length > Change.MaxPieces ) session.Notify( "Too many pieces at once" );
		else if ( Send( change ) ) Learn( "remove" );
	}

	void PickUp( IEnumerable<int> ids, bool copy )
	{
		var parts = course.WithMounted( ids ).ToArray();
		if ( parts.Length == 0 ) return;
		if ( parts.Length > Change.MaxPieces ) { session.Notify( "Too many pieces at once" ); return; }
		selected.Clear();
		carried = parts;
		Learn( copy ? "copy" : "move" );
		copying = copy;
		plan = null;
		planKey = default;
		hand = Editing.Root( parts ) is Piece root ? Editing.Holding( root ) : new( PieceKind.Block );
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
			else if ( over == 0 ) selected.Clear();
			else { PickUp( selected.Contains( over ) ? selected.ToArray() : new[] { over }, false ); return; }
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

		CourseView.Current?.Highlight( marks );
		Count = selected.Count;
		if ( boxed && boxing ) Hint = $"{marks.Count} parts";
		else if ( rock >= 0 ) Hint = Tips( ("rock", "X  Clear rock") );
		else
		{
			var tips = selected.Count + over == 0 ? Tips( ("select", "Shift + drag  Select several") ) : Tips( ("move", "Click  Move"), ("copy", "C  Copy"), ("remove", "X  Remove") );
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
			if ( ring?.IsValid != true ) ring = new( Previews, "Brush" );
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
		if ( Input.Pressed( "Rotate" ) ) Rotate( root?.Info.Structure != false );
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
		var aim = Aimed( Placing.Targets( root?.Kind ?? PieceKind.Block, skip ), root?.Info.Structure ?? carried.Any( p => p.Info.Structure ) );
		if ( carried.Any( p => p.Info.Structure ) ) ShowGrid( aim );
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
					problem ??= course.Check( change, session.Bodies( change ).ToArray() );
					plan = new() { Pieces = placed, Change = problem == null ? change : null, Problem = problem };
					ShowGhosts( placed, _ => problem == null ? GhostLook.Selected : GhostLook.Invalid );
				}
				planKey = key;
			}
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
