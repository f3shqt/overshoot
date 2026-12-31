namespace Overshoot;

/// <summary>The edit panel's side of the builder: change finished parts of one family, or the part in hand. The world
/// shows a change while a slider moves. It is sent, as one step to undo, when the slider is let go.</summary>
public sealed partial class Builder
{
	const string Remembered = "overshoot/part-settings.json";
	/// <summary>How long to wait for the host before showing the parts as they really are.</summary>
	const float AnswerTime = 1.5f;

	/// <summary>Finished parts as the course has them. Empty while the part in hand is being changed.</summary>
	Piece[] edited = Array.Empty<Piece>();
	/// <summary>The same parts as the player wants them.</summary>
	Piece[] wanted = Array.Empty<Piece>();
	/// <summary>How to get from one to the other, with whatever is fixed to them.</summary>
	Change draft = new();
	bool awaiting;
	RealTimeUntil answerDue;
	Sketch throwLine;
	Dictionary<string, ulong> remembered = new();

	public bool PanelOpen { get; private set; }
	public bool ChangingHand => PanelOpen && edited.Length == 0;
	/// <summary>How many finished parts the panel changes together.</summary>
	public int PanelCount => edited.Length;
	public PieceKind PanelKind => ChangingHand ? hand.Kind : wanted[0].Kind;
	public PieceSettings PanelSettings => ChangingHand ? hand.Settings : wanted[0].Settings;
	/// <summary>Parts of different families only have moving, copying and deleting in common.</summary>
	public bool PanelIsMixed => edited.Any( p => PieceFamily.Of( p.Kind ) != PieceFamily.Of( edited[0].Kind ) );
	/// <summary>Every part in the panel is this type.</summary>
	public bool IsType( PieceKind kind ) => PanelKind == kind && wanted.All( p => p.Kind == kind );
	public bool AtStandard => PanelSettings == default && wanted.All( p => p.Settings == default );
	/// <summary>Why the parts cannot be like this, or null.</summary>
	public string PanelProblem { get; private set; }
	/// <summary>Plates turn on the spot, each on its own. Other parts turn together.</summary>
	public bool CanTurn => TurnsTogether || (edited.Length == 1 || edited.Length > 1 && edited.All( p => p.Info.Pad )) && VisibleTurns().Any();
	int StepsRound => TurnsTogether ? 4 : Editing.StepsRound( edited[0].Info );

	static bool Changeable( PieceKind kind ) => PieceFamily.Of( kind ).Kinds.Count > 1 || PieceInfo.Of( kind ).Options.Count > 0;
	bool CanChangeHand => InHand is PieceKind kind && Changeable( kind );

	// ---- opening and closing

	void OpenPanel( IEnumerable<int> ids )
	{
		var parts = ids.Select( course.Find ).OfType<Piece>().ToArray();
		if ( parts.Length == 0 ) return;
		if ( parts.Length > Change.MaxPieces ) { session.Notify( $"{Change.MaxPieces} parts is the most you can change at once" ); return; }
		Learn( "change" );
		edited = wanted = parts;
		draft = new();
		PanelProblem = null;
		awaiting = false;
		PanelOpen = true;
		if ( overhead ) selected.Clear();
	}

	void OpenPanelForHand()
	{
		Learn( "hand" );
		edited = Array.Empty<Piece>();
		wanted = plan?.Pieces.Take( 1 ).ToArray() ?? Array.Empty<Piece>();
		PanelProblem = null;
		PanelOpen = true;
	}

	public void ClosePanel()
	{
		if ( !PanelOpen ) return;
		PanelOpen = false;
		ForgetHandle();
		if ( !awaiting ) ForgetDraft();
		edited = wanted = Array.Empty<Piece>();
		throwLine?.Hide();
		HideAll();
	}

	/// <summary>A click beside the panel goes on to the part that was clicked, or closes it.</summary>
	public void ClickPast( Ray ray )
	{
		int id = ChangingHand ? 0 : PointedAt( ray ).Piece;
		ClosePanel();
		if ( id != 0 ) OpenPanel( new[] { id } );
	}

	// ---- sliders

	/// <summary>The one the player sees on the left comes first.</summary>
	public IEnumerable<PieceOption> PanelOptions
	{
		get
		{
			if ( PanelIsMixed ) return Array.Empty<PieceOption>();
			var options = PieceInfo.Of( PanelKind ).Options.Where( o => o.Setting != PieceSetting.Size || !IsGate );
			return EndIsOnTheLeft ? options : options.OrderBy( o => o.Setting switch { PieceSetting.StartRise => 1, PieceSetting.EndRise => 2, PieceSetting.Turn => 3, _ => 0 } );
		}
	}

	/// <summary>A gate has no ring.</summary>
	bool IsGate => edited.Any( p => p.Partner != 0 );

	/// <summary>Whether the ride goes from right to left on screen.</summary>
	bool EndIsOnTheLeft => wanted.Length == 0 || wanted[0].Info.Track is not { } track || Vector3.Dot( wanted[0].Rotation * track.Reach, View.WorldRotation.Left ) > 0;

	public string NameOf( PieceOption option ) => option.Setting switch
	{
		PieceSetting.EndRise => EndIsOnTheLeft ? "Left end" : "Right end",
		PieceSetting.StartRise => EndIsOnTheLeft ? "Right end" : "Left end",
		_ => option.Name
	};

	public string ValueOf( PieceOption option )
	{
		float value = option.Value( PanelSettings );
		if ( !option.IsAngle ) return $"{value:0}";
		if ( value == 0 ) return "Straight";
		return option.Setting == PieceSetting.Turn ? $"{MathF.Abs( value ):0}°" : $"{MathF.Abs( value ):0}° {(value > 0 ? "up" : "down")}";
	}

	// ---- changing

	public void ChooseType( PieceKind kind )
	{
		if ( IsType( kind ) ) return;
		Want( p => p.Kind == kind ? p : Editing.Retyped( p, kind ) );
		SendWanted();
	}

	public void Slide( PieceSetting setting, int steps )
	{
		if ( PanelSettings[setting] != steps || wanted.Any( p => p.Settings[setting] != steps ) )
			Want( p => WithSteps( p, setting, steps ) );
	}

	static Piece WithSteps( Piece part, PieceSetting setting, int steps ) =>
		part.Info.Option( setting ) == null ? part : part with { Settings = part.Info.Settled( part.Settings.With( setting, steps ) ) };

	public void ResetSettings()
	{
		Want( p => p with { Settings = default } );
		SendWanted();
	}

	void Want( Func<Piece, Piece> change )
	{
		if ( ChangingHand )
		{
			var held = change( hand.NewPiece( Vector3.Zero, Rotation.Identity ) );
			hand = hand with { Kind = held.Kind, Settings = held.Settings };
			if ( wanted.Length > 0 ) wanted = new[] { Placing.At( course, lastAim, hand ).Piece };
			return;
		}
		var ways = Editing.Changed( course, edited, change ).ToArray();
		Propose( ways.FirstOrDefault( way => ProblemWith( way ) == null ) ?? ways[0] );
	}

	void ProposeOnce( Change change )
	{
		if ( !change.Added.SequenceEqual( draft.Added ) ) Propose( change );
	}

	void Propose( Change change )
	{
		ShowFromCourse( draft.Removed.ExceptBy( change.Removed.Select( p => p.Id ), p => p.Id ) );
		draft = change;
		PanelProblem = ProblemWith( change );
		var after = change.Added.ToDictionary( p => p.Id );
		wanted = edited.Select( p => after[p.Id] ).ToArray();
		CourseView.Current?.Show( change.Added );
	}

	/// <summary>The slider was let go, or a button was pressed.</summary>
	public void SendWanted()
	{
		if ( ChangingHand ) { RememberHand(); return; }
		if ( wanted.SequenceEqual( edited ) ) return;
		awaiting = Send( draft );
		answerDue = AnswerTime;
		if ( !awaiting ) ShowAsBuilt();
	}

	void ShowAsBuilt()
	{
		wanted = edited;
		PanelProblem = null;
		awaiting = false;
		ForgetDraft();
	}

	/// <summary>Draw everything the draft touched the way the course has it.</summary>
	void ForgetDraft()
	{
		ShowFromCourse( draft.Removed );
		draft = new();
	}

	void ShowFromCourse( IEnumerable<Piece> parts ) => CourseView.Current?.Show( parts.Select( p => course.Find( p.Id ) ).OfType<Piece>() );

	/// <summary>Turn to the next angle there is room for. Neighbours in a row often leave only the half turn.</summary>
	public void TurnEdited( int direction )
	{
		if ( !CanTurn || awaiting ) return;
		var bodies = session.Bodies().ToArray();
		var turn = VisibleTurns().Select( steps => EditedTurned( steps * direction ) ).FirstOrDefault( change => course.Check( change, bodies ) == null );
		if ( turn == null ) session.Notify( "No room to turn that" );
		else if ( Send( turn ) ) Reload();
	}

	/// <summary>Steps after which the parts, or something fixed to them, look different.</summary>
	IEnumerable<int> VisibleTurns()
	{
		var steps = Enumerable.Range( 1, StepsRound - 1 );
		if ( TurnsTogether ) return steps;
		bool carrying = edited.All( p => p.Info.Directionless ) && course.WithMounted( edited.Select( p => p.Id ) ).Count > edited.Length;
		return carrying ? steps : steps.Where( step => edited.Any( p => Editing.LooksTurned( p, step ) ) );
	}

	/// <summary>Whatever is fixed to a part turns with it.</summary>
	Change EditedTurned( int steps )
	{
		if ( TurnsTogether )
		{
			var all = EditedWithMounted;
			return new Change { Removed = all, Added = Editing.TurnedTogether( all, steps ) };
		}
		var before = new List<Piece>();
		var after = new List<Piece>();
		foreach ( var part in edited )
		{
			var parts = course.WithMounted( new[] { part.Id } ).ToArray();
			before.AddRange( parts );
			after.AddRange( Editing.Follow( parts, part, Editing.TurnedInPlace( part, steps ) ) );
		}
		return new Change { Removed = before.ToArray(), Added = after.ToArray() };
	}

	public void CopyEdited()
	{
		var ids = edited.Select( p => p.Id ).ToArray();
		Take( BuildItem.Remote );
		PickUp( ids, true );
	}

	public void RemoveEdited()
	{
		var ids = edited.Select( p => p.Id ).ToArray();
		ClosePanel();
		selected.Clear();
		Remove( ids );
	}

	// ---- every frame

	void PanelUpdate()
	{
		Hint = "";
		if ( ChangingHand )
		{
			if ( Input.Pressed( "Use" ) ) { ClosePanel(); return; }
			ShowGhosts( wanted, _ => GhostLook.Valid );
		}
		else
		{
			if ( HandlesOpen ) HandlesUpdate();
			else PanelKeys();
			if ( PanelOpen ) Reload();
			if ( !PanelOpen ) return;
			CourseView.Current?.Highlight( wanted.Select( p => p.Id ), PanelProblem != null ? GhostLook.Invalid : GhostLook.Selected );
		}
		ShowThrow();
	}

	/// <summary>The usual building keys act on the parts in the panel.</summary>
	void PanelKeys()
	{
		if ( Input.Pressed( "Undo" ) ) Undo();
		else if ( Input.Pressed( "Rotate" ) ) TurnEdited( Input.Down( "Run" ) ? -1 : 1 );
		else if ( Input.Pressed( "Duplicate" ) ) CopyEdited();
		else if ( Input.Pressed( "Delete" ) ) RemoveEdited();
	}

	/// <summary>Catch up with the course: my own change arrived, or someone else changed or removed a part.</summary>
	void Reload()
	{
		var now = edited.Select( p => course.Find( p.Id ) ).OfType<Piece>().ToArray();
		if ( now.Length == 0 ) { ClosePanel(); return; }
		if ( awaiting && now.SequenceEqual( edited ) )
		{
			if ( answerDue ) ShowAsBuilt();
			return;
		}
		if ( now.SequenceEqual( edited ) ) return;
		ForgetHandle();
		edited = now;
		ShowAsBuilt();
	}

	/// <summary>Where a runner would come down.</summary>
	void ShowThrow()
	{
		if ( wanted.Length != 1 || !Flight.Shows( wanted[0].Kind ) ) { throwLine?.Hide(); return; }
		var path = Flight.From( course, wanted[0], Ahead );
		if ( !throwLine.IsValid() ) throwLine = Sketch.On( Previews, "Throw line" );
		throwLine.Begin();
		float distance = (wanted[0].Position - Eye.Position).Length;
		float half = Width( 1.2f, distance );
		for ( int i = 1; i < path.Count; i++ )
		{
			throwLine.Line( path[i - 1], path[i], half );
			throwLine.Wall( path[i - 1], path[i], -half, half );
		}
		throwLine.Circle( path[^1] + Vector3.Up * 2, 24, half );
		throwLine.End( new Color( 1, .74f, .28f, .9f ) );
	}

	// ---- what was last used

	PieceSettings LastSettings( PieceKind kind )
	{
		var settings = new PieceSettings( remembered.GetValueOrDefault( PieceInfo.Of( kind ).Icon ) );
		return PieceInfo.Of( kind ).Accepts( settings ) ? settings : default;
	}

	/// <summary>The slot the part came from keeps its new type, and every type keeps its own settings.</summary>
	void RememberHand()
	{
		var key = hand.Info.Icon;
		if ( SlotActive ) Assign( Slot, key );
		HeldItem = key;
		remembered[key] = hand.Settings.Packed;
		try
		{
			FileSystem.Data.CreateDirectory( "overshoot" );
			FileSystem.Data.WriteJson( Remembered, remembered );
		}
		catch ( Exception e ) { Log.Warning( $"Part settings not saved: {e.Message}" ); }
	}
}
