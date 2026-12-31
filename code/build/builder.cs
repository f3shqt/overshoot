namespace Overshoot;

public sealed partial class Builder : Component, ITool
{
	const string EditToolKey = "edit";
	const float ClampVolume = .35f;
	const float MinLevelLook = .2f;

	public static Builder Current { get; private set; }

	public bool Building => HeldItem.Length > 0;
	public bool PaletteOpen { get; private set; }
	public bool CapturesControl => PaletteOpen;
	public string Hint { get; private set; } = "";
	public int LastSlot { get; private set; }
	public bool HoldsLastSlot => Building && HeldItem == hotbar[LastSlot];
	public string HeldItem { get; private set; } = "";
	public PieceKind? InHand => BuildItem.Find( HeldItem )?.Kind;
	public GroundTool? Tool => BuildItem.Find( HeldItem )?.Tool;
	public bool EditTool => HeldItem == EditToolKey;
	public IReadOnlyList<string> Hotbar => hotbar.Keys;
	public int HotbarHash => hotbar.Keys.Aggregate( 0, HashCode.Combine );
	public int Count { get; private set; }
	public bool IsDraggingLine => Count > 1;

	public IReadOnlyList<Piece> PreviewPieces => plan?.Pieces ?? Array.Empty<Piece>();
	public IReadOnlyCollection<int> Held => carriedIds ?? (IReadOnlyCollection<int>)selected;
	public Vector3? BrushCentre => Tool != null ? brushCentre : null;
	public float? BrushRadius => BrushCentre != null ? brushRadius : null;
	/// <summary>Overhead only. Structures go on this height unless the mouse is on a part. Null for the ground.</summary>
	public float? WorkHeight { get; set; }

	readonly HotbarSlots hotbar = new();
	readonly BuildLessons lessons = new();
	readonly UndoHistory history = new();
	readonly BuildPreviews previews = new();
	Session session;
	Course course;
	Change pendingUndo;
	Hand hand;
	bool wasOverhead;

	CameraComponent View => session.IsValid() && session.Camera.IsValid() ? session.Camera : Scene.Camera;
	Ray Eye => BuildView.Aim( View );
	BBox[] RiderBodies => session.Bodies().ToArray();
	IBuildView BuildView => session.View;
	bool Clicked => BuildView.AcceptsClicks && Input.Pressed( "Attack1" );
	bool InGesture => dragging || boxing || painting;

	Vector3 LevelLook
	{
		get
		{
			if ( !View.IsValid() ) return Vector3.Forward;
			var rotation = View.WorldRotation;
			bool looksStraightDown = rotation.Forward.WithZ( 0 ).Length <= MinLevelLook;
			return looksStraightDown ? rotation.Up : rotation.Forward;
		}
	}

	protected override void OnEnabled() => Current = this;

	protected override void OnStart()
	{
		hotbar.Load();
		lessons.Load();
	}

	protected override void OnDestroy()
	{
		if ( session.IsValid() ) session.Committed -= OnCommitted;
		previews.Destroy();
		if ( Current == this ) Current = null;
	}

	protected override void OnUpdate()
	{
		FollowCurrentSession();
		if ( !session.IsValid() || course == null || !session.Playing || !session.Local.IsValid() || !View.IsValid() )
		{
			PaletteOpen = false;
			Rest();
			return;
		}
		if ( wasOverhead != BuildView.Overhead )
		{
			// A line begun from one view makes no sense in the other. The part itself stays in hand.
			wasOverhead = BuildView.Overhead;
			Rest();
		}
		TogglePalette();
		if ( !session.Control )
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
		if ( BuildView.AcceptsClicks && Input.Pressed( "Attack2" ) ) BackOutOneStep();
		else UseHeldItem();
	}

	void FollowCurrentSession()
	{
		var current = Session.Current;
		if ( current != session )
		{
			if ( session.IsValid() ) session.Committed -= OnCommitted;
			session = current;
			if ( session.IsValid() ) session.Committed += OnCommitted;
		}
		if ( session?.Course == course ) return;
		course = session?.Course;
		PutAway();
		history.Clear();
		pendingUndo = null;
	}

	void TogglePalette()
	{
		bool replacedByOverheadBar = BuildView.Overhead;
		if ( replacedByOverheadBar ) PaletteOpen = false;
		else if ( (PaletteOpen || session.Control) && Input.Pressed( "Palette" ) ) PaletteOpen = !PaletteOpen;
	}

	void UseHeldItem()
	{
		if ( EditTool ) EditUpdate();
		else if ( Tool is GroundTool tool ) GroundUpdate( tool );
		else if ( InHand != null ) PlaceUpdate();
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
		if ( item?.Kind is PieceKind kind ) hand = new( kind, Placing.NearestQuarter( LevelLook ) );
	}

	public void PutAway()
	{
		LetGo();
		HeldItem = "";
		Hint = "";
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
		if ( InGesture || carried != null || selected.Count > 0 ) LetGo();
		else PutAway();
	}

	void LetGo()
	{
		StopGesture();
		carried = null;
		carriedIds = null;
		selected.Clear();
		ClearPreview();
	}

	void Rest()
	{
		Hint = "";
		if ( InGesture ) StopGesture();
		ClearPreview();
	}

	void StopGesture()
	{
		dragging = boxing = painting = false;
		flattenHeight = null;
		Count = 0;
	}

	void ClearPreview()
	{
		ForgetPlan();
		brushCentre = null;
		previews.HideAll();
		CourseView.Current?.Highlight( null );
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
		float wheel = BuildView.Overhead ? 0 : Input.MouseWheel.y;
		if ( wheel != 0 && Tool != null ) ResizeBrush( wheel > 0 ? WheelRadiusStep : -WheelRadiusStep );
		else if ( wheel != 0 && !dragging && carried == null ) step = wheel > 0 ? -1 : 1;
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
		if ( change == null || !session.Local.IsValid() || change.Author != session.Local.Slot ) return;
		if ( change.Terrain.Length > 0 ) dabAnswerDue = 0;
		if ( pendingUndo != null && Editing.WriteSameRecords( pendingUndo, change ) )
		{
			pendingUndo = null;
			return;
		}
		if ( change.Added.Length > 0 ) PlayClamp( change.Added[0].Position );
		history.Add( change, stroke );
	}

	static void PlayClamp( Vector3 position )
	{
		var sound = Sound.Play( "sounds/factory/clamp.sound", position );
		if ( sound.IsValid() ) sound.Volume = ClampVolume;
	}

	void Undo()
	{
		if ( InGesture || carried != null )
		{
			LetGo();
			return;
		}
		if ( history.IsEmpty )
		{
			session.Notify( "Nothing to undo" );
			return;
		}
		var undo = history.TakeLast().Inverse();
		if ( undo.IsEmpty ) return;
		if ( course.FindProblem( undo, RiderBodies ) is string problem )
		{
			session.Notify( $"Can't undo that. {problem}" );
			return;
		}
		pendingUndo = undo;
		session.Submit( undo );
	}

	bool TrySubmit( Change change )
	{
		if ( change == null || change.IsEmpty ) return false;
		if ( course.FindProblem( change, RiderBodies ) is string problem )
		{
			session.Notify( problem );
			return false;
		}
		session.Submit( change );
		return true;
	}
}
