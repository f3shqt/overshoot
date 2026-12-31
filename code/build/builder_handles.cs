namespace Overshoot;

/// <summary>Handles on finished parts in the overhead editor. Arrows move them. While Shift is held there are grips to
/// stretch and bend, and while Ctrl is held there are rings to turn.</summary>
public sealed partial class Builder
{
	Grip? pulledGrip;
	Vector2 pullOffset;
	bool HoldsHandle => moving != null || pulledGrip != null || pulledSide != null || turning != null;

	enum HandleSet { Move, Stretch, Turn }
	HandleSet ShownHandles => moving != null ? HandleSet.Move : turning != null ? HandleSet.Turn
		: HoldsHandle || Input.Down( "Run" ) ? HandleSet.Stretch : Input.Down( "Duck" ) ? HandleSet.Turn : HandleSet.Move;

	public bool HandlesOpen => PanelOpen && !ChangingHand && BuildView.Overhead;
	/// <summary>The panel has the mouse and the keys to itself.</summary>
	public bool PanelTakesControl => PanelOpen && !HandlesOpen;
	/// <summary>What the handle under the mouse does, or empty.</summary>
	public string HandleLabel { get; private set; } = "";

	/// <summary>Settings that no handle changes.</summary>
	public IEnumerable<PieceOption> SliderOptions => HandlesOpen ? PanelOptions.Where( option => ShownGrips.All( grip => grip.Setting != option.Setting ) ) : PanelOptions;

	Piece HandledPart => wanted[0];
	IEnumerable<Grip> ShownGrips => StretchesTogether ? Array.Empty<Grip>() : Grips.Of( HandledPart ).Where( grip => PanelOptions.Any( option => option.Setting == grip.Setting ) );
	HandleView Handles => new( View );

	void HandlesUpdate()
	{
		if ( HoldsHandle )
		{
			DragHandle();
			if ( !Input.Down( "Attack1" ) ) LetGoOfHandle();
			return;
		}
		PanelKeys();
		if ( PanelOpen ) Choose();
		if ( !PanelOpen ) return;
		if ( BuildView.Free && Input.Pressed( "Attack2" ) ) { ClosePanel(); return; }

		var grip = GripUnderMouse;
		var side = SideUnderMouse;
		var arrow = ArrowUnderMouse;
		var dial = DialUnderMouse;
		HandleLabel = grip is { } pointedAt ? LabelOf( pointedAt ) : side is { } end ? LabelOf( end, Editing.Bounds( wanted ) )
			: arrow is { } way ? way.OnlyUpright ? "Up or down" : "Move" : dial != null ? "Rotate" : "";
		Hint = edited.Length > 1 && !Editing.CanHang( edited ) ? "Flags and loose pads only move along the ground"
			: Tips( ("drag", "Drag  Move"), ("stretching", "Shift  Stretch"), ("turning", "Ctrl  Rotate") );
		if ( !Click ) return;
		if ( HandleLabel == "" ) ClickBesideHandles();
		else if ( awaiting ) return;
		else if ( arrow is { } taken ) GrabArrow( taken );
		else if ( grip is { } chosen ) GrabGrip( chosen );
		else if ( side is { } pulled ) GrabSide( pulled );
		else if ( dial is { } held ) GrabRing( held );
	}

	Grip? GripUnderMouse => BuildView.Free && ShownHandles == HandleSet.Stretch ? Handles.GripAt( Mouse.Position, HandledPart, ShownGrips ) : null;

	string LabelOf( Grip grip )
	{
		var option = PanelOptions.First( o => o.Setting == grip.Setting );
		return $"{NameOf( option )}  {ValueOf( option )}";
	}

	void GrabGrip( Grip grip )
	{
		if ( Handles.KnobOf( HandledPart, grip ) is not { } knob ) return;
		pulledGrip = grip;
		pullOffset = knob - Mouse.Position;
	}

	/// <summary>The click counts for the world. The parts that were open are still the selection.</summary>
	void ClickBesideHandles()
	{
		var ids = edited.Select( p => p.Id ).ToArray();
		bool onMiddle = ShowsArrows && Handles.IsOnMiddle( Mouse.Position, Editing.MiddleOf( wanted ) );
		ClosePanel();
		selected.UnionWith( ids );
		EditUpdate();
		if ( !onMiddle || !boxing ) return;
		// There can be a gap in the middle of a group.
		boxing = false;
		grabbed = ids[0];
	}

	void DragHandle()
	{
		if ( pulledGrip is { } grip )
		{
			PullGrip( grip );
			HandleLabel = LabelOf( grip );
		}
		else if ( pulledSide is { } side ) PullSide( side );
		else if ( moving is { } move ) DragArrow( move );
		else if ( turning is { } turn ) DragRing( turn );
	}

	void PullGrip( Grip grip )
	{
		var target = Mouse.Position + pullOffset;
		int before = PanelSettings[grip.Setting];
		int steps = new[] { -1, 1 }.Select( direction => StepsTowards( target, grip, before, direction ) ).MinBy( found => MissOf( grip, found, target ) );
		if ( steps != before ) Propose( Pulled( grip, steps ) );
	}

	/// <summary>Walks one way for as long as that brings the knob closer to the target, whatever path the knob takes there.</summary>
	int StepsTowards( Vector2 target, Grip grip, int steps, int direction )
	{
		float miss = MissOf( grip, steps, target );
		while ( MissOf( grip, steps + direction, target ) is var closer && closer < miss )
		{
			steps += direction;
			miss = closer;
		}
		return steps;
	}

	float MissOf( Grip grip, int steps, Vector2 target )
	{
		var part = WithoutLift( Pulled( grip, steps ).Added[0], edited[0], grip );
		return Handles.KnobOf( part, Grips.Matching( part, grip ) ) is { } knob ? (knob - target).Length : float.MaxValue;
	}

	/// <summary>A bank that bends down is lifted to stay out of the ground. The knob would then never follow the mouse down.</summary>
	static Piece WithoutLift( Piece part, Piece before, Grip grip )
	{
		if ( !Runs.CanJoin( part ) ) return part;
		bool holdsEnd = grip.Edge == Edge.Start;
		float lift = Runs.JointOf( part, holdsEnd, 0 ).At.z - Runs.JointOf( before, holdsEnd, 0 ).At.z;
		return part with { Position = part.Position - Vector3.Up * lift };
	}

	Change Pulled( Grip grip, int steps ) => Editing.Pulled( course, edited, p => WithSteps( p, grip.Setting, steps ), grip );

	void LetGoOfHandle()
	{
		var lesson = ShownHandles switch { HandleSet.Move => "drag", HandleSet.Turn => "turning", _ => "stretching" };
		ForgetHandle();
		if ( wanted.SequenceEqual( edited ) ) { ShowAsBuilt(); return; }
		Learn( lesson );
		SendWanted();
	}

	void ForgetHandle()
	{
		pulledGrip = null;
		pulledSide = null;
		moving = null;
		turning = null;
		HandleLabel = "";
	}

	/// <summary>True when a handle was held. The parts go back to how they were.</summary>
	bool CancelHandle()
	{
		if ( !HoldsHandle ) return false;
		ForgetHandle();
		ShowAsBuilt();
		return true;
	}

	/// <summary>Drawn here because the camera has moved for this frame by now.</summary>
	protected override void OnPreRender()
	{
		if ( !overhead || !View.IsValid() ) return;
		using var hud = View.BeginHud();
		if ( boxing && boxed ) Handles.DrawBox( hud, pressedAt, Mouse.Position );
		if ( HandlesOpen ) DrawHandles( hud );
	}

	void DrawHandles( Painter hud )
	{
		if ( ShownHandles == HandleSet.Stretch ) DrawStretching( hud );
		else if ( ShownHandles == HandleSet.Turn ) DrawRings( hud );
		else if ( ShowsArrows ) DrawArrows( hud );
	}

	void DrawStretching( Painter hud )
	{
		var part = HandledPart;
		var lit = pulledGrip ?? (HoldsHandle ? null : GripUnderMouse);
		var litSide = pulledSide ?? (HoldsHandle ? null : SideUnderMouse);
		var box = Editing.Bounds( wanted );
		foreach ( var side in ShownSides )
			if ( pulledSide == null || side == pulledSide ) Handles.DrawSide( hud, box, side, lit: side == litSide );
		foreach ( var grip in ShownGrips )
		{
			bool isLit = lit is { } chosen && chosen.IsSameAs( grip );
			if ( pulledGrip == null || isLit ) Handles.DrawGrip( hud, part, grip, isLit );
		}
	}
}
