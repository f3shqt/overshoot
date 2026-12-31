namespace Overshoot;

/// <summary>Arrows that move finished parts, and rings that turn them, in the overhead editor.</summary>
public sealed partial class Builder
{
	/// <param name="From">Where the mouse took hold of it.</param>
	readonly record struct Moving( MoveHandle Handle, Vector3 From );
	readonly record struct Turning( Dial Dial, float From );

	Moving? moving;
	Turning? turning;

	// ---- moving

	bool ShowsArrows => ShownHandles == HandleSet.Move && Editing.CanHang( wanted );
	MoveHandle? ArrowUnderMouse => BuildView.Free && ShowsArrows ? Handles.MoveHandleAt( Mouse.Position, Editing.MiddleOf( wanted ) ) : null;
	Piece[] EditedWithMounted => course.WithMounted( edited.Select( p => p.Id ) ).ToArray();

	void GrabArrow( MoveHandle handle )
	{
		if ( handle.Reached( Editing.MiddleOf( wanted ), Eye ) is { } at ) moving = new( handle, at );
	}

	void DragArrow( Moving move )
	{
		if ( move.Handle.Reached( move.From, Eye ) is not { } at ) return;
		var shift = Placing.InSteps( at - move.From );
		var parts = EditedWithMounted;
		ProposeOnce( new Change { Removed = parts, Added = Editing.Shifted( parts, shift ) } );
		HandleLabel = move.Handle.OnlyUpright ? $"Height  {HeightAboveGround( Editing.FootOf( wanted ) ):0}" : $"Moved  {shift.Length:0}";
	}

	void DrawArrows( Painter hud )
	{
		var middle = Editing.MiddleOf( wanted );
		var lit = moving?.Handle ?? ArrowUnderMouse;
		Handles.DrawMiddle( hud, middle );
		foreach ( var handle in MoveHandle.All )
			if ( moving == null || handle == lit ) Handles.DrawMoveHandle( hud, handle, middle, lit: handle == lit );
	}

	// ---- turning

	/// <summary>Plates and props turn on the surface they are fixed to. Zones stay level.</summary>
	IEnumerable<Dial> ShownDials
	{
		get
		{
			if ( !Editing.CanHang( edited ) ) return CanTurn ? new[] { Handles.DialOn( HandledPart ) } : Array.Empty<Dial>();
			var middle = Editing.MiddleOf( wanted );
			var level = Handles.DialAlong( Side.Upright, middle );
			return EditedGroup.Tilts ? new[] { Handles.DialFacing( middle ), Handles.DialAlong( 0, middle ), Handles.DialAlong( 1, middle ), level } : new[] { level };
		}
	}

	Dial? DialUnderMouse => BuildView.Free && ShownHandles == HandleSet.Turn ? Handles.DialAt( Mouse.Position, ShownDials ) : null;

	void GrabRing( Dial dial )
	{
		if ( Handles.DegreesAt( dial, Mouse.Position ) is { } from ) turning = new( dial, from );
	}

	void DragRing( Turning turn )
	{
		if ( Handles.DegreesAt( turn.Dial, Mouse.Position ) is not { } to ) return;
		float step = EditedGroup.Tilts ? Placing.Degrees : 360f / StepsRound;
		float degrees = MathF.Round( MathF.IEEERemainder( to - turn.From, 360 ) / step ) * step;
		HandleLabel = $"{(int)degrees}°";
		ProposeOnce( EditedTurned( turn.Dial.Axis, degrees ) );
	}

	/// <summary>Upright quarter turns stay on the grid. Any other turn is about the middle.</summary>
	Change EditedTurned( Vector3 axis, float degrees )
	{
		float usualStep = 360f / StepsRound;
		bool usual = !EditedGroup.Tilts || axis == Vector3.Up && degrees % usualStep == 0 && edited.All( p => Placing.QuarterOf( p.Rotation ) >= 0 );
		if ( usual ) return EditedTurned( (int)(degrees / usualStep) );
		var parts = EditedWithMounted;
		return new Change { Removed = parts, Added = Editing.Turned( parts, Editing.MiddleOf( edited ), axis, degrees ) };
	}

	void DrawRings( Painter hud )
	{
		if ( turning is { } held ) { Handles.DrawRing( hud, held.Dial, lit: true, whole: true ); return; }
		var lit = DialUnderMouse;
		foreach ( var dial in ShownDials ) Handles.DrawRing( hud, dial, lit: dial == lit, whole: false );
	}
}
