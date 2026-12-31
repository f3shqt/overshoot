namespace Overshoot;

public sealed class Builder : Component, ITool
{
	const string EditToolKey = "edit";
	const float ClampVolume = .35f;

	public static Builder Current { get; private set; }

	public bool Building => HeldItem.Length > 0;
	public bool PaletteOpen { get; private set; }
	public bool CapturesControl => PaletteOpen;
	public string Hint => bench.Hint;
	public int LastSlot { get; private set; }
	public bool HoldsLastSlot => Building && HeldItem == hotbar[LastSlot];
	public string HeldItem { get; private set; } = "";
	public PieceKind? InHand => BuildItem.Find( HeldItem )?.Kind;
	public GroundTool? Tool => BuildItem.Find( HeldItem )?.Tool;
	public bool EditTool => HeldItem == EditToolKey;
	public IReadOnlyList<string> Hotbar => hotbar.Keys;
	public int HotbarHash => hotbar.Keys.Aggregate( 0, HashCode.Combine );
	public int Count => bench.Count;
	public bool IsDraggingLine => Count > 1;

	public IReadOnlyList<Piece> PreviewPieces => bench.Planner.Plan?.Pieces ?? Array.Empty<Piece>();
	public IReadOnlyCollection<int> Held => editing.HeldIds;
	public Vector3? BrushCentre => Tool != null ? brush.Centre : null;
	public float? BrushRadius => BrushCentre != null ? brush.Radius : null;
	/// <summary>Overhead only. Structures go on this height unless the mouse is on a part. Null for the ground.</summary>
	public float? WorkHeight
	{
		get => bench.Eye.WorkHeight;
		set => bench.Eye.WorkHeight = value;
	}

	readonly HotbarSlots hotbar = new();
	readonly Workbench bench = new();
	readonly GroundBrush brush;
	readonly PlaceTool placing;
	readonly EditTool editing;
	readonly UndoHistory history = new();
	Change pendingUndo;
	bool wasOverhead;

	Session Session => bench.Session;
	Course Course => bench.Course;
	BuildTool HeldTool => EditTool ? editing : Tool != null ? brush : InHand != null ? placing : null;
	bool InGesture => HeldTool?.InGesture == true;

	public Builder()
	{
		brush = new( bench );
		placing = new( bench );
		editing = new( bench );
	}

	protected override void OnEnabled() => Current = this;

	protected override void OnStart()
	{
		hotbar.Load();
		bench.Lessons.Load();
	}

	protected override void OnDestroy()
	{
		if ( Session.IsValid() ) Session.Committed -= OnCommitted;
		bench.Previews.Destroy();
		if ( Current == this ) Current = null;
	}

	protected override void OnUpdate()
	{
		FollowCurrentSession();
		if ( !Session.IsValid() || Course == null || !Session.Playing || !Session.Local.IsValid() || !bench.Eye.Camera.IsValid() )
		{
			PaletteOpen = false;
			Rest();
			return;
		}
		if ( wasOverhead != Session.View.Overhead )
		{
			// A line begun from one view makes no sense in the other. The part itself stays in hand.
			wasOverhead = Session.View.Overhead;
			Rest();
		}
		TogglePalette();
		if ( !Session.Control )
		{
			Rest();
			return;
		}

		ChooseItem();
		if ( Input.Pressed( "Undo" ) ) Undo();
		if ( !Building )
		{
			Rest();
			return;
		}
		if ( bench.Eye.AcceptsClicks && Input.Pressed( "Attack2" ) ) BackOutOneStep();
		else UseHeldItem();
	}

	void FollowCurrentSession()
	{
		var current = Session.Current;
		if ( current != Session )
		{
			if ( Session.IsValid() ) Session.Committed -= OnCommitted;
			bench.Session = current;
			if ( Session.IsValid() ) Session.Committed += OnCommitted;
		}
		if ( Session?.Course == Course ) return;
		bench.Course = Session?.Course;
		PutAway();
		history.Clear();
		pendingUndo = null;
	}

	void TogglePalette()
	{
		bool replacedByOverheadBar = Session.View.Overhead;
		if ( replacedByOverheadBar ) PaletteOpen = false;
		else if ( (PaletteOpen || Session.Control) && Input.Pressed( "Palette" ) ) PaletteOpen = !PaletteOpen;
	}

	void UseHeldItem()
	{
		bool copies = HeldTool == placing && !placing.InGesture && Input.Pressed( "Duplicate" );
		if ( copies && bench.Eye.HoveredPieceId() is int hovered )
		{
			Take( EditToolKey );
			editing.PickUp( new[] { hovered }, copy: true );
		}
		else HeldTool?.Update();
	}

	public void Assign( int slot, string key ) => hotbar.Assign( slot, key );
	public void Swap( int a, int b ) => hotbar.Swap( a, b );
	public void ClosePalette() => PaletteOpen = false;

	public void Take( string key )
	{
		PaletteOpen = false;
		var item = BuildItem.Find( key );
		if ( key != EditToolKey && item == null )
		{
			PutAway();
			return;
		}
		LetGo();
		HeldItem = key;
		int slot = hotbar.SlotOf( key );
		if ( slot >= 0 && hotbar[LastSlot] != key ) LastSlot = slot;
		if ( Tool is GroundTool tool ) brush.Tool = tool;
		if ( item?.Kind is PieceKind kind ) bench.Planner.Hand = new( kind, Placing.NearestQuarter( bench.Eye.LevelLook ) );
	}

	public void PutAway()
	{
		LetGo();
		HeldItem = "";
		bench.Hint = "";
	}

	void ITool.ClosePanel() => ClosePalette();

	public void Close()
	{
		ClosePalette();
		PutAway();
	}

	public bool TryStepBack()
	{
		if ( PaletteOpen )
		{
			ClosePalette();
			return true;
		}
		if ( !Building ) return false;
		BackOutOneStep();
		return true;
	}

	void BackOutOneStep()
	{
		if ( InGesture || editing.HoldsParts ) LetGo();
		else PutAway();
	}

	void LetGo() => HeldTool?.LetGo();

	void Rest()
	{
		bench.Hint = "";
		HeldTool?.Rest();
	}

	void ChooseItem()
	{
		for ( int slot = 0; slot < HotbarSlots.Count; slot++ )
			if ( Input.Pressed( $"Slot{slot + 1}" ) )
			{
				if ( slot == LastSlot && HoldsLastSlot ) PutAway();
				else TakeSlot( slot );
				return;
			}
		if ( Input.Pressed( "BuildTool" ) )
		{
			if ( EditTool ) PutAway();
			else Take( EditToolKey );
			return;
		}
		int step = Input.Pressed( "SlotNext" ) ? 1 : Input.Pressed( "SlotPrev" ) ? -1 : 0;
		float wheel = Session.View.Overhead ? 0 : Input.MouseWheel.y;
		if ( wheel != 0 && Tool != null ) brush.ResizeByWheel( wheel );
		else if ( wheel != 0 && !placing.InGesture && !editing.IsCarrying ) step = wheel > 0 ? -1 : 1;
		if ( step != 0 ) StepThroughSlots( step );
	}

	void StepThroughSlots( int step )
	{
		bool bringsBackLastItem = !HoldsLastSlot && hotbar[LastSlot].Length > 0;
		TakeSlot( bringsBackLastItem ? LastSlot : (LastSlot + step + HotbarSlots.Count) % HotbarSlots.Count );
	}

	void TakeSlot( int slot )
	{
		LastSlot = slot;
		if ( hotbar[slot].Length > 0 ) Take( hotbar[slot] );
		else PutAway();
	}

	void OnCommitted( Change change )
	{
		if ( change == null || !Session.Local.IsValid() || change.Author != Session.Local.Slot ) return;
		if ( change.Terrain.Length > 0 ) brush.DabAnswered();
		if ( pendingUndo != null && Editing.WriteSameRecords( pendingUndo, change ) )
		{
			pendingUndo = null;
			return;
		}
		if ( change.Added.Length > 0 ) PlayClamp( change.Added[0].Position );
		history.Add( change, brush.Stroke );
	}

	static void PlayClamp( Vector3 position )
	{
		var sound = Sound.Play( "sounds/factory/clamp.sound", position );
		if ( sound.IsValid() ) sound.Volume = ClampVolume;
	}

	void Undo()
	{
		if ( InGesture || editing.IsCarrying )
		{
			LetGo();
			return;
		}
		if ( history.IsEmpty )
		{
			Session.Notify( "Nothing to undo" );
			return;
		}
		var undo = history.TakeLast().Inverse();
		if ( undo.IsEmpty ) return;
		if ( Course.FindProblem( undo, bench.RiderBodies ) is string problem )
		{
			Session.Notify( $"Can't undo that. {problem}" );
			return;
		}
		pendingUndo = undo;
		Session.Submit( undo );
	}
}
