namespace Overshoot;

/// <summary>The local player's hands: the hotbar, the part or tool being held, and undo. Everything it does ends in
/// <see cref="Session.Submit"/>. Placing, editing and the ground brushes are in the other Builder files.</summary>
public sealed partial class Builder : Component
{
	public static Builder Current { get; private set; }
	public const int Slots = 9;
	const string Edit = "edit", Saved = "overshoot/hotbar.json", Known = "overshoot/build-hints.json";
	const int UndoLimit = 50;

	/// <summary>Something is in hand.</summary>
	public bool Building => HeldItem.Length > 0;
	public bool PaletteOpen { get; private set; }
	public string Hint { get; private set; } = "";
	/// <summary>The hotbar slot last used, 0 to 8. It is only lit while <see cref="SlotActive"/>.</summary>
	public int Slot { get; private set; }
	public bool SlotActive => Building && HeldItem == hotbar[Slot];
	/// <summary>Item key of what is in hand, "edit" for the edit tool, or empty.</summary>
	public string HeldItem { get; private set; } = "";
	/// <summary>The part in hand, the brush in hand, or neither.</summary>
	public PieceKind? InHand => BuildItem.Find( HeldItem )?.Kind;
	public GroundTool? Tool => BuildItem.Find( HeldItem )?.Tool;
	public bool EditTool => HeldItem == Edit;
	/// <summary>Nine item keys. Empty for a free slot.</summary>
	public IReadOnlyList<string> Hotbar => hotbar;
	/// <summary>Parts in the current drag, selection or carried set.</summary>
	public int Count { get; private set; }

	/// <summary>The live preview, for showing friends. Empty when there is none.</summary>
	public IReadOnlyList<Piece> PreviewPieces => plan?.Pieces ?? Array.Empty<Piece>();
	/// <summary>A click now would place at least part of the preview.</summary>
	public bool PreviewValid => plan?.Change != null;
	/// <summary>IDs of finished parts being moved, copied or selected.</summary>
	public IReadOnlyCollection<int> Held => carriedIds ?? (IReadOnlyCollection<int>)selected;
	/// <summary>Centre of the ground brush on the surface, null when no brush is showing.</summary>
	public Vector3? BrushCentre => Tool != null ? brushAt : null;
	public float? BrushRadius => BrushCentre != null ? radius : null;
	/// <summary>Overhead only. Structures go on this height unless the mouse is on a part. Null for the ground.</summary>
	public float? WorkHeight { get; set; }
	float? WorkPlane => BuildView.Overhead ? WorkHeight : null;

	readonly string[] hotbar = BuildItem.Defaults.ToArray();
	readonly List<(Change Change, int Stroke)> history = new();
	Session session;
	Course course;
	Change undoing;
	Hand hand;
	GameObject previews;
	readonly Dictionary<PieceKind, List<PieceGhost>> ghosts = new();
	Sketch grid, ring;
	(int, int, float, int, float) gridAt;
	bool overhead;
	Dictionary<string, int> learned = new();

	protected override void OnEnabled() => Current = this;
	protected override void OnStart()
	{
		LoadHotbar();
		learned = FileSystem.Data.ReadJsonOrDefault<Dictionary<string, int>>( Known, null ) ?? new();
	}

	protected override void OnDestroy()
	{
		if ( session.IsValid() ) session.Committed -= Accepted;
		if ( previews.IsValid() ) previews.Destroy();
		if ( Current == this ) Current = null;
	}

	// ---- the hotbar

	void LoadHotbar()
	{
		try
		{
			var saved = FileSystem.Data.ReadJsonOrDefault<string[]>( Saved, null );
			if ( saved == null || saved.Length != Slots ) return;
			for ( int i = 0; i < Slots; i++ ) hotbar[i] = BuildItem.Find( saved[i] ) != null ? saved[i] : "";
		}
		catch ( Exception e ) { Log.Warning( $"Hotbar not read: {e.Message}" ); }
	}

	void SaveHotbar()
	{
		try
		{
			FileSystem.Data.CreateDirectory( "overshoot" );
			FileSystem.Data.WriteJson( Saved, hotbar );
		}
		catch ( Exception e ) { Log.Warning( $"Hotbar not saved: {e.Message}" ); }
	}

	/// <summary>Put an item in a slot, or clear it with an empty key.</summary>
	public void Assign( int slot, string key )
	{
		if ( (uint)slot >= Slots ) return;
		key = BuildItem.Find( key )?.Key ?? "";
		if ( hotbar[slot] == key ) return;
		hotbar[slot] = key;
		SaveHotbar();
	}

	public void Swap( int a, int b )
	{
		if ( (uint)a >= Slots || (uint)b >= Slots || a == b ) return;
		(hotbar[a], hotbar[b]) = (hotbar[b], hotbar[a]);
		SaveHotbar();
	}

	public void ClosePalette() => PaletteOpen = false;

	public void Take( PieceKind kind ) => Take( PieceInfo.Of( kind ).Icon );
	public void TakeTool( GroundTool tool ) => Take( BuildItem.All.First( i => i.Tool == tool ).Key );
	public void TakeSelect() => Take( Edit );

	/// <summary>Take an item in hand. The palette closes, ready to build.</summary>
	public void Take( string key )
	{
		PaletteOpen = false;
		if ( key != Edit && BuildItem.Find( key ) == null ) { PutAway(); return; }
		Drop();
		HeldItem = key;
		int slot = Array.IndexOf( hotbar, key );
		if ( slot >= 0 && hotbar[Slot] != key ) Slot = slot;
		if ( BuildItem.Find( key )?.Kind is PieceKind kind ) hand = new( kind, Placing.Nearest( Ahead ) );
	}

	void TakeSlot( int slot, bool toggle )
	{
		if ( toggle && slot == Slot && SlotActive ) { PutAway(); return; }
		Slot = slot;
		if ( hotbar[slot].Length > 0 ) Take( hotbar[slot] );
		else PutAway();
	}

	public void PutAway()
	{
		Drop();
		HeldItem = "";
		Hint = "";
	}

	/// <summary>Back out one step. True when Escape was used here.</summary>
	public bool Cancel()
	{
		if ( PaletteOpen ) { ClosePalette(); return true; }
		if ( StepBack() ) return true;
		if ( !Building ) return false;
		PutAway();
		return true;
	}

	/// <summary>Let go of a line, a carried set or a selection, but keep the tool.</summary>
	bool StepBack()
	{
		bool busy = dragging || carried != null || boxing || selected.Count > 0 || painting;
		Drop();
		return busy;
	}

	/// <summary>Forget everything half done.</summary>
	void Drop()
	{
		dragging = boxing = painting = false;
		carried = null;
		brushAt = null;
		selected.Clear();
		plan = null;
		planKey = default;
		flat = null;
		Count = 0;
		HideAll();
	}

	// ---- every frame

	CameraComponent View => session.IsValid() && session.Camera.IsValid() ? session.Camera : Scene.Camera;
	/// <summary>The crosshair on foot, the mouse from above.</summary>
	Ray Eye => BuildView.Aim( View );
	static bool Click => BuildView.Free && Input.Pressed( "Attack1" );

	/// <summary>Level direction up the screen, even when looking straight down.</summary>
	Vector3 Ahead
	{
		get
		{
			if ( !View.IsValid() ) return Vector3.Forward;
			var turn = View.WorldRotation;
			return turn.Forward.WithZ( 0 ).Length > .2f ? turn.Forward : turn.Up;
		}
	}

	/// <summary>Lines keep about the same width on screen from any height.</summary>
	static float Width( float half, float distance ) => half * MathF.Pow( 2, MathF.Round( MathF.Log2( MathF.Max( 1, distance / 700 ) ) ) );

	protected override void OnUpdate()
	{
		Attach();
		if ( !session.IsValid() || course == null || !session.Playing || !session.Local.IsValid() || !View.IsValid() )
		{
			PaletteOpen = false;
			Rest();
			return;
		}
		bool riding = session.Local.Vehicle.IsValid();
		if ( overhead != BuildView.Overhead )
		{
			// A line begun from one view makes no sense in the other. The part itself stays in hand.
			overhead = BuildView.Overhead;
			Rest();
		}
		// From above, the overhead bar takes the palette's place.
		if ( riding || overhead ) PaletteOpen = false;
		else if ( Radio.Current?.PanelOpen != true && Input.Pressed( "Palette" ) ) PaletteOpen = !PaletteOpen;
		if ( riding || !session.Control ) { Rest(); return; }

		Choose();
		if ( Input.Pressed( "Undo" ) ) Undo();
		if ( !Building ) { Rest(); return; }
		if ( BuildView.Free && Input.Pressed( "Attack2" ) )
		{
			if ( !StepBack() ) PutAway();
			return;
		}
		var item = BuildItem.Find( HeldItem );
		if ( EditTool ) EditUpdate();
		else if ( item?.Tool is GroundTool tool ) GroundUpdate( tool );
		else if ( item?.Kind != null ) PlaceUpdate();
	}

	/// <summary>Hands off while a menu is open or the player drives. The part stays chosen for afterwards.</summary>
	void Rest()
	{
		Hint = "";
		if ( dragging || painting || boxing ) { dragging = painting = boxing = false; flat = null; Count = 0; }
		plan = null;
		planKey = default;
		brushAt = null;
		HideAll();
	}

	void Attach()
	{
		var now = Session.Current;
		if ( now != session )
		{
			if ( session.IsValid() ) session.Committed -= Accepted;
			session = now;
			if ( session.IsValid() ) session.Committed += Accepted;
		}
		if ( session?.Course == course ) return;
		course = session?.Course;
		PutAway();
		history.Clear();
		undoing = null;
	}

	void Choose()
	{
		for ( int i = 0; i < Slots; i++ )
			if ( Input.Pressed( $"Slot{i + 1}" ) ) { TakeSlot( i, true ); return; }
		if ( Input.Pressed( "BuildTool" ) )
		{
			if ( EditTool ) PutAway();
			else Take( Edit );
			return;
		}
		int step = Input.Pressed( "SlotNext" ) ? 1 : Input.Pressed( "SlotPrev" ) ? -1 : 0;
		float wheel = overhead ? 0 : Input.MouseWheel.y;
		if ( wheel != 0 && BuildItem.Find( HeldItem )?.Tool != null ) Resize( wheel > 0 ? 50 : -50 );
		else if ( wheel != 0 && !dragging && carried == null ) step = wheel > 0 ? -1 : 1;
		// The first notch brings back the last part. After that it moves along the bar.
		if ( step != 0 ) TakeSlot( SlotActive || hotbar[Slot].Length == 0 ? (Slot + step + Slots) % Slots : Slot, false );
	}

	// ---- hints

	/// <summary>A hint retires once the player has done the thing three times.</summary>
	const int Enough = 3;

	void Learn( string key )
	{
		int n = learned.GetValueOrDefault( key );
		if ( n >= Enough ) return;
		learned[key] = n + 1;
		try
		{
			FileSystem.Data.CreateDirectory( "overshoot" );
			FileSystem.Data.WriteJson( Known, learned );
		}
		catch ( Exception e ) { Log.Warning( $"Hints not saved: {e.Message}" ); }
	}

	static string Join( params string[] parts ) => string.Join( "   ·   ", parts.Where( p => p.Length > 0 ) );
	string Tips( params (string Key, string Text)[] tips ) => Join( tips.Where( t => learned.GetValueOrDefault( t.Key ) < Enough ).Select( t => t.Text ).ToArray() );

	// ---- undo

	void Accepted( Change change )
	{
		if ( change == null || !session.Local.IsValid() || change.Author != session.Local.Slot ) return;
		if ( change.Terrain.Length > 0 ) dabWait = 0;
		if ( undoing != null && Editing.Same( undoing, change ) ) { undoing = null; return; }
		if ( change.Added.Length > 0 )
		{
			var sound = Sound.Play( "sounds/factory/clamp.sound", change.Added[0].Position );
			if ( sound.IsValid() ) sound.Volume = .35f;
		}
		bool dab = change.Added.Length + change.Removed.Length + change.Hidden.Length == 0;
		if ( dab && history.Count > 0 && history[^1].Stroke == stroke && Grading.Merge( history[^1].Change, change ) is { } whole )
		{
			history[^1] = (whole, stroke);
			return;
		}
		history.Add( (change, dab ? stroke : -1) );
		if ( history.Count > UndoLimit ) history.RemoveAt( 0 );
	}

	void Undo()
	{
		if ( dragging || boxing || painting || carried != null ) { StepBack(); return; }
		if ( history.Count == 0 ) { session.Notify( "Nothing to undo" ); return; }
		var back = history[^1].Change.Inverse();
		history.RemoveAt( history.Count - 1 );
		if ( back.Empty ) return;
		if ( course.Check( back, session.Bodies( back ).ToArray() ) is { } problem ) { session.Notify( $"Can't undo that. {problem}" ); return; }
		undoing = back;
		session.Submit( back );
	}

	/// <summary>Check with fresh positions and send. The host still has the last word.</summary>
	bool Send( Change change )
	{
		if ( change == null || change.Empty ) return false;
		if ( course.Check( change, session.Bodies( change ).ToArray() ) is { } problem ) { session.Notify( problem ); return false; }
		session.Submit( change );
		return true;
	}

	// ---- previews

	GameObject Previews
	{
		get
		{
			if ( !previews.IsValid() )
			{
				previews = new GameObject( true, "Build previews" ) { NetworkMode = NetworkMode.Never };
				ghosts.Clear();
				grid = ring = null;
			}
			return previews;
		}
	}

	void ShowGhosts( IReadOnlyList<Piece> pieces, Func<int, GhostLook> look )
	{
		var used = new Dictionary<PieceKind, int>();
		var root = Previews;
		for ( int i = 0; i < pieces.Count; i++ )
		{
			var p = pieces[i];
			if ( !ghosts.TryGetValue( p.Kind, out var pool ) ) ghosts[p.Kind] = pool = new();
			int n = used.GetValueOrDefault( p.Kind );
			used[p.Kind] = n + 1;
			if ( n == pool.Count ) pool.Add( PieceArt.Ghost( root, p.Kind ).GetComponent<PieceGhost>() );
			var ghost = pool[n];
			ghost.GameObject.Enabled = true;
			ghost.Place( p.Position, p.Rotation );
			ghost.Show( look( i ) );
		}
		foreach ( var (kind, pool) in ghosts )
			for ( int i = used.GetValueOrDefault( kind ); i < pool.Count; i++ ) pool[i].GameObject.Enabled = false;
	}

	void HideGhosts()
	{
		foreach ( var pool in ghosts.Values )
			foreach ( var ghost in pool )
				if ( ghost.IsValid() ) ghost.GameObject.Enabled = false;
	}

	void HideAll()
	{
		HideGhosts();
		grid?.Hide();
		ring?.Hide();
		gridAt = default;
		CourseView.Current?.Highlight( null );
	}

	/// <summary>A faint 50 unit grid around the crosshair, lying on the ground or on the deck that is aimed at.</summary>
	void ShowGrid( Aim aim )
	{
		if ( !aim.Hit || aim.Normal.z < .5f ) { grid?.Hide(); gridAt = default; return; }
		bool flat = aim.Piece != 0 || aim.Air;
		const int Half = 6;
		const float Step = Placing.Grid;
		var at = ((int)MathF.Round( aim.Point.x / Step ), (int)MathF.Round( aim.Point.y / Step ), flat ? MathF.Round( aim.Point.z ) : 0, course.Revision + 1, Width( .4f, aim.Distance ));
		if ( at == gridAt ) return;
		gridAt = at;
		if ( grid?.IsValid != true ) grid = new( Previews, "Grid" );
		grid.Begin();
		var g = course.Ground;
		Vector3 P( int x, int y )
		{
			var p = new Vector3( (at.Item1 + x) * Step, (at.Item2 + y) * Step, 0 );
			return p.WithZ( (flat ? aim.Point.z : g.HeightAt( p )) + .8f );
		}
		void Line( Vector3 a, Vector3 b )
		{
			if ( flat || g.Solid( (a + b) / 2 + new Vector3( .1f, .1f, 0 ) ) ) grid.Line( a, b, at.Item5 );
		}
		for ( int i = -Half; i <= Half; i++ )
			for ( int j = -Half; j < Half; j++ )
			{
				// Trim the corners so that it reads as a patch around the crosshair.
				if ( i * i + (j + .5f) * (j + .5f) > Half * Half ) continue;
				Line( P( i, j ), P( i, j + 1 ) );
				Line( P( j, i ), P( j + 1, i ) );
			}
		grid.End( new Color( .65f, 1, .93f, .3f ) );
	}
}
