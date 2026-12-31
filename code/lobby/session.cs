namespace Overshoot;

public sealed partial class Session : Component, Component.INetworkListener
{
	public static Session Current { get; private set; }
	public const int Capacity = 4;
	internal const float PlayFieldOfView = 80;
	const float AutosaveSeconds = 90;

	public bool Host => !Networking.IsClient;
	public bool Online { get; private set; }
	public bool AtTitle { get; private set; } = true;
	public bool Busy { get; private set; }
	public bool MenuOpen { get; private set; }
	public bool Playing => !AtTitle && !Busy && !MenuOpen;
	public bool Control => Playing && !Tools.Any( tool => tool.CapturesControl );
	public Course Course { get; private set; }
	public Rider Local { get; private set; }
	public CameraComponent Camera { get; internal set; }
	public Link Link { get; private set; }
	internal Menu Menu { get; set; }
	/// <summary>Innermost first, which is the order Escape closes them in.</summary>
	internal IReadOnlyList<ITool> Tools { get; set; } = Array.Empty<ITool>();
	public IBuildView View { get; internal set; } = OnFootView.Instance;

	public string Notice { get; private set; } = "";
	public float NoticeAge => sinceNotice;
	public string Hint => hints?.Shown ?? "";
	public string Status { get; private set; } = "";
	public string WorldName { get; private set; } = "";
	public IEnumerable<string> Friends =>
		Scene.GetAll<Rider>().Where( rider => rider != Local ).OrderBy( rider => rider.Slot ).Select( rider => rider.DisplayName );

	readonly Game.Overlay platformOverlay = new();
	HintBoard hints;
	TimeUntil nextAutosave;
	TimeSince sinceNotice;
	bool wasOverhead;

	int PlayerCount
	{
		get
		{
			if ( AtTitle ) return 0;
			if ( !Online ) return 1;
			return Host ? guests.Count + 1 : Scene.GetAll<Rider>().Count();
		}
	}

	protected override void OnEnabled() => Current = this;

	protected override void OnStart()
	{
		hints = HintBoard.Load();
		if ( Networking.IsClient ) Join();
		else ShowTitle();
	}

	protected override void OnUpdate()
	{
		UpdateCursor();
		if ( Control ) hints.Show( Tools );
		else hints.Clear();
		if ( Busy )
		{
			AdvanceLoading();
			if ( Busy || AtTitle ) return;
		}
		if ( !AtTitle && Online && FriendsLobby.IsClosed )
		{
			SaveAndLeaveClosedLobby();
			return;
		}
		if ( Opening ) AdvanceOpeningToFriends();
		if ( !AtTitle )
		{
			SendWorldToGuests();
			FollowHost();
			AutosaveWhenDue();
		}
		HandleEscape();
	}

	void SaveAndLeaveClosedLobby()
	{
		bool lostChanges = CanSave && !TrySave();
		ShowTitle( lostChanges ? "The lobby closed and your last changes could not be saved." : "The lobby closed." );
	}

	void UpdateCursor()
	{
		bool overhead = View.Overhead && !MenuOpen && !Busy;
		bool justWentOverhead = overhead && !wasOverhead;
		bool menuShown = !Busy && (AtTitle || MenuOpen);
		// While overhead the editor owns the mouse, so it is handed over once and then left alone.
		if ( !overhead ) Mouse.Visibility = menuShown ? MouseVisibility.Visible : MouseVisibility.Auto;
		else if ( justWentOverhead ) Mouse.Visibility = MouseVisibility.Visible;
		wasOverhead = overhead;
	}

	void HandleEscape()
	{
		if ( platformOverlay.IsOpen || Busy ) return;
		if ( !Input.EscapePressed && !Input.Pressed( "Menu" ) ) return;
		bool escapeBelongsToPlatform = AtTitle && Menu?.AtHome != false;
		if ( escapeBelongsToPlatform ) return;
		Input.EscapePressed = false;
		if ( AtTitle || MenuOpen ) Menu?.Back();
		else if ( !Tools.Any( tool => tool.TryStepBack() ) ) OpenMenu();
	}

	public void Notify( string text )
	{
		Notice = text ?? "";
		sinceNotice = 0;
	}

	protected override void OnDisabled() => Mouse.Visibility = MouseVisibility.Auto;

	protected override void OnDestroy()
	{
		if ( CanSave && Course != null && worldSave.HasNewChanges( Course ) ) TrySave();
		if ( Current == this ) Current = null;
	}
}
