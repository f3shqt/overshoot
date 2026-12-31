namespace Overshoot;

public sealed class OverheadEditor : Component, ICameraModifier, ITool
{
	const int AfterRiderCamera = 300;
	const float GlideSeconds = .35f, SteeringRate = 14, VisitingRate = 5, FocusHeightRate = 3;
	const float EntryAimReach = 3000, EntryFocusDistance = 500, MaxVisitDistance = 1800;
	const float LandingPatienceSeconds = 1;
	const float MaxWheelNotches = 4, DesignScreenHeight = 1080;
	const float GroundSampleShare = .08f;
	const float MinSinkSpeed = 20, SinkRate = 4, NoticeableLift = .01f;
	const float CeilingClearance = 25;
	const float NearPlaneShare = .02f, MinNearPlane = 5, MaxNearPlane = 60;
	const float FigureVisibleBlend = .3f;

	public static OverheadEditor Current { get; private set; }
	public string HintOverride => active ? hints?.Line ?? "" : null;
	public IBuildView View => view;
	public bool Dropping { get; private set; }
	internal static bool MouseOverInterface { get; set; }

	int ICameraModifier.CameraOrder => AfterRiderCamera;

	readonly OverheadView view = new();
	bool active;
	float overheadShare;
	OverheadLens lens, goalLens;
	float easingRate = SteeringRate;
	float previousDistance = 1500, previousPitch = 48;
	float lift;
	Vector3 eye;
	Rotation look;
	Course course;
	CameraLoan cameraLoan;
	bool waitingToLand;
	RealTimeUntil landingPatienceEnds;
	string itemBeforeDropping = "";

	GameObject props, figure;
	WorkGrid workGrid;
	OverheadHints hints;

	protected override void OnEnabled() => Current = this;

	protected override void OnStart()
	{
		hints = OverheadHints.Load();
		FriendTags.Create( GameObject );
	}

	protected override void OnDisabled() => Release();

	protected override void OnDestroy()
	{
		Release();
		if ( Current == this ) Current = null;
	}

	void EnterOnceLanded()
	{
		var session = Session.Current;
		if ( active || !session.IsValid() || !session.Control || !session.Local.IsValid() || !session.Camera.IsValid() ) return;
		waitingToLand = !session.Local.StockController.IsOnGround;
		if ( waitingToLand ) landingPatienceEnds = LandingPatienceSeconds;
		else Enter( session );
	}

	void Enter( Session session )
	{
		course = session.Course;
		if ( overheadShare <= 0 ) cameraLoan = new( session.Camera );
		float yaw = session.Local.StockController.EyeAngles.yaw;
		goalLens = new OverheadLens( EntryFocus( session, yaw ), yaw, previousPitch, previousDistance ).Within( course.Ground.Extent );
		lens = goalLens;
		easingRate = SteeringRate;
		lift = 0;
		active = true;
		MouseOverInterface = Dropping = false;
		view.Enter();
		Mouse.Visibility = MouseVisibility.Visible;
		UpdateView();
		UpdateCursor();
	}

	Vector3 EntryFocus( Session session, float yaw )
	{
		var view = session.Camera.WorldTransform;
		var aim = Aiming.Cast( course, view.Position, view.Rotation.Forward, EntryAimReach, IsStructure );
		return aim.Hit ? aim.Point : session.Local.WorldPosition + Rotation.FromYaw( yaw ).Forward * EntryFocusDistance;
	}

	public void Exit()
	{
		if ( Dropping ) StopDropping();
		else Leave();
	}

	public void Leave()
	{
		if ( Dropping ) StopDropping();
		if ( !active ) return;
		active = false;
		previousDistance = goalLens.Distance;
		previousPitch = goalLens.Pitch;
		if ( Builder.Current.IsValid() ) Builder.Current.WorkHeight = WorkLevel.OnTheGround;
		view.Leave();
		Mouse.Visibility = MouseVisibility.Auto;
		hints.Clear();
		workGrid?.Hide();
	}

	public bool TryStepBack()
	{
		if ( !active ) return false;
		Exit();
		return true;
	}

	public void Close()
	{
		Leave();
		view.AcceptsClicks = true;
	}

	void Release()
	{
		if ( active ) Leave();
		waitingToLand = false;
		if ( overheadShare > 0 || HasCameraLoan ) FinishGlideHome();
	}

	bool HasCameraLoan => cameraLoan?.HasCamera == true;

	void FinishGlideHome()
	{
		overheadShare = 0;
		view.AcceptsClicks = true;
		cameraLoan?.GiveBackFog();
		if ( Session.Current?.Course == course ) cameraLoan?.GiveBackView();
		cameraLoan = null;
		if ( figure.IsValid() ) figure.Enabled = false;
	}

	public void StartDropping()
	{
		if ( !active || Dropping ) return;
		var builder = Builder.Current;
		// With empty hands, Escape can only mean taking back the drop.
		itemBeforeDropping = builder.IsValid() ? builder.HeldItem : "";
		builder?.PutAway();
		Dropping = true;
	}

	void StopDropping()
	{
		Dropping = false;
		if ( itemBeforeDropping.Length > 0 ) Builder.Current?.Take( itemBeforeDropping );
		itemBeforeDropping = "";
	}

	void DropRiderAtMouse()
	{
		var session = Session.Current;
		if ( FindLanding() is not Vector3 feet )
		{
			session.Notify( "No room to stand there" );
			return;
		}
		session.Local.Movement?.Place( feet, lens.Yaw );
		Leave();
	}

	Vector3? FindLanding()
	{
		var aim = AimAtMouse();
		return aim.Hit ? Landing.Find( course, aim.Point, IsFreeInScene ) : null;
	}

	bool IsFreeInScene( Vector3 feet ) =>
		StandingRoom.IsFreeOfRidersAndScenery( Scene, feet, Session.Current.FriendBodies() );

	static bool IsStructure( Piece piece ) => piece.Info.IsStructure;

	Aim AimAtMouse() => Aiming.Cast( course, view.CursorRay.Position, view.CursorRay.Forward, view.Reach, IsStructure );

	Aim AimAtLevel( float level ) => Aiming.OnPlane( course, view.CursorRay.Position, view.CursorRay.Forward, view.Reach, level );

	public void Visit( RiderPresence friend )
	{
		if ( !active || !friend.IsValid() ) return;
		var focus = friend.State.Overhead && friend.State.LookPoint is Vector3 lookPoint ? lookPoint : friend.WorldPosition;
		goalLens = (goalLens with { Focus = focus, Distance = MathF.Min( goalLens.Distance, MaxVisitDistance ) }).Within( course.Ground.Extent );
		easingRate = VisitingRate;
	}

	protected override void OnUpdate()
	{
		var session = Session.Current;
		bool courseReplaced = session.IsValid() && session.Course != course && (active || overheadShare > 0);
		if ( !IsReady( session ) || courseReplaced )
		{
			Release();
			return;
		}
		overheadShare = Math.Clamp( overheadShare + (active ? 1 : -1) * Time.Delta / GlideSeconds, 0, 1 );
		if ( active ) UpdateOverhead( session );
		else UpdateOnFoot( session );
	}

	static bool IsReady( Session session ) =>
		session.IsValid() && !session.AtTitle && !session.Busy && session.Local.IsValid()
		&& session.Local.StockController.IsValid() && session.Camera.IsValid() && session.Course != null;

	void UpdateOnFoot( Session session )
	{
		if ( overheadShare <= 0 && HasCameraLoan ) FinishGlideHome();
		if ( session.Control && Input.Pressed( "Overhead" ) ) EnterOnceLanded();
		else if ( waitingToLand ) WaitToLand( session );
		UpdateFigure( session.Local, null );
	}

	void WaitToLand( Session session )
	{
		if ( session.Local.StockController.IsOnGround )
		{
			EnterOnceLanded();
			return;
		}
		if ( !landingPatienceEnds ) return;
		waitingToLand = false;
		session.Notify( "Land first" );
	}

	void UpdateOverhead( Session session )
	{
		bool control = session.Control;
		if ( control && Input.Pressed( "Overhead" ) )
		{
			Leave();
			return;
		}
		bool orbiting = control && Input.Down( "Orbit" );
		if ( control ) Steer( orbiting );
		FollowGroundHeight();
		lens = lens.Toward( goalLens, easingRate, RealTime.Delta );
		UpdateView();
		UpdateCursor();

		bool mouseInWorld = control && overheadShare >= 1 && !orbiting && !MouseOverInterface;
		view.AcceptsClicks = mouseInWorld && !Dropping;
		var landing = mouseInWorld && Dropping ? FindLanding() : null;
		if ( mouseInWorld ) HandleWorldInput();
		if ( !active ) return;
		UpdateFigure( session.Local, landing );
		UpdateWorkGrid();
		UpdateHint( control );
	}

	void HandleWorldInput()
	{
		if ( Dropping )
		{
			if ( Input.Pressed( "Attack2" ) ) StopDropping();
			else if ( Input.Pressed( "Attack1" ) ) DropRiderAtMouse();
		}
		else if ( Input.Pressed( "Jump" ) )
		{
			DropRiderAtMouse();
			// The same key must not make the rider hop on arrival.
			if ( !active ) Input.Clear( "Jump" );
		}
		bool raising = Input.Down( "Duck" ) && Input.MouseWheel.y != 0;
		if ( active && !Dropping && raising ) MoveWorkLevel( Input.MouseWheel.y > 0 ? 1 : -1 );
	}

	void Steer( bool orbiting )
	{
		var previousGoal = goalLens;
		if ( !Input.AnalogMove.IsNearlyZero() ) goalLens = goalLens.Pan( Input.AnalogMove, RealTime.Delta );
		if ( orbiting ) goalLens = goalLens.Orbit( Mouse.Delta * (DesignScreenHeight / MathF.Max( 1, Screen.Height )) );
		if ( Input.Pressed( "CameraMode" ) || Input.Keyboard.Pressed( "LEFTARROW" ) ) goalLens = goalLens.TurnLeft( 1 );
		if ( Input.Pressed( "Use" ) || Input.Keyboard.Pressed( "RIGHTARROW" ) ) goalLens = goalLens.TurnLeft( -1 );
		float wheel = Input.MouseWheel.y;
		if ( wheel != 0 && !MouseOverInterface && !Input.Down( "Duck" ) )
		{
			var aim = AimAtMouse();
			goalLens = goalLens.ZoomAbout( aim.Hit ? aim.Point : goalLens.Focus, Math.Clamp( wheel, -MaxWheelNotches, MaxWheelNotches ) );
		}
		if ( goalLens == previousGoal ) return;
		goalLens = goalLens.Within( course.Ground.Extent );
		easingRate = SteeringRate;
	}

	void FollowGroundHeight()
	{
		var focus = goalLens.Focus;
		float targetHeight = Builder.Current?.WorkHeight ?? AverageGroundHeight( focus ) ?? focus.z;
		float share = Easing.ShareCovered( FocusHeightRate, RealTime.Delta );
		goalLens = goalLens with { Focus = focus.WithZ( Easing.Mix( focus.z, targetHeight, share ) ) };
	}

	float? AverageGroundHeight( Vector3 focus )
	{
		var ground = course.Ground;
		if ( !ground.IsSolid( focus ) ) return null;
		float sum = 0;
		int count = 0;
		foreach ( var point in OverheadLens.CentreAndSides( focus, goalLens.Distance * GroundSampleShare ) )
		{
			if ( !ground.IsSolid( point ) ) continue;
			sum += ground.HeightAt( point );
			count++;
		}
		return sum / count;
	}

	void UpdateView()
	{
		eye = lens.Eye;
		look = lens.Rotation;
		float neededLift = OverheadLens.LiftOutOfCourse( course, eye ).z - eye.z;
		float sunkLift = lift - MathF.Max( MinSinkSpeed, lift ) * SinkRate * RealTime.Delta;
		lift = neededLift >= lift ? neededLift : MathF.Max( neededLift, sunkLift );
		if ( lift < NoticeableLift ) return;
		eye.z += lift;
		var towardFocus = lens.Focus - eye;
		bool straightDown = towardFocus.WithZ( 0 ).Length <= 1;
		if ( !straightDown ) look = Rotation.LookAt( towardFocus );
	}

	void UpdateCursor() => view.CursorRay = OverheadLens.RayThroughPixel( eye, look, Mouse.Position, Screen.Size );

	void MoveWorkLevel( int layers )
	{
		var builder = Builder.Current;
		if ( !builder.IsValid() ) return;
		var aim = builder.WorkHeight is float level ? AimAtLevel( level ) : AimAtMouse();
		var point = aim.Hit ? aim.Point : goalLens.Focus;
		bool overGround = course.Ground.IsSolid( point );
		float groundHeight = overGround ? course.Ground.HeightAt( point ) : course.Preset.KillZ + WorldPreset.KillZClearance;
		float? start = builder.WorkHeight;
		if ( !overGround ) start ??= WorkLevel.NearestLayer( goalLens.Focus.z );
		builder.WorkHeight = WorkLevel.Move( start, groundHeight, layers, course.Preset.Ceiling - CeilingClearance );
	}

	void ICameraModifier.ModifyCamera( CameraComponent camera, ref CameraView view )
	{
		if ( overheadShare <= 0 || cameraLoan?.IsOf( camera ) != true || Session.Current?.Course != course ) return;
		float share = Easing.SmoothStep( overheadShare );
		view.Position = Vector3.Lerp( view.Position, eye, share );
		view.Rotation = Rotation.Slerp( view.Rotation, look, share );
		float riderFieldOfView = camera.FovAxis == CameraComponent.Axis.Vertical ? view.FieldOfView : Screen.CreateVerticalFieldOfView( view.FieldOfView );
		view.FieldOfView = Easing.Mix( riderFieldOfView, OverheadLens.VerticalFieldOfView, share );
		// A far near plane keeps thin lines steady.
		view.ZNear = MathF.Max( view.ZNear, Math.Clamp( lens.Distance * NearPlaneShare, MinNearPlane, MaxNearPlane ) * share );
		camera.FovAxis = CameraComponent.Axis.Vertical;
		camera.FieldOfView = view.FieldOfView;
		camera.WorldPosition = view.Position;
		camera.WorldRotation = view.Rotation;
		cameraLoan.PushFogAway( lens.Distance * share );
	}

	GameObject Props => props.IsValid() ? props : props = Kit.Child( GameObject, "Overhead", Vector3.Zero, Rotation.Identity );

	void UpdateFigure( Rider rider, Vector3? landing )
	{
		if ( overheadShare <= FigureVisibleBlend )
		{
			if ( figure.IsValid() ) figure.Enabled = false;
			return;
		}
		if ( !figure.IsValid() )
		{
			figure = Kit.Child( Props, "My rider", Vector3.Zero, Rotation.Identity );
			Avatar.Create( figure, Connection.Local );
		}
		figure.Enabled = true;
		figure.WorldPosition = landing ?? rider.WorldPosition;
		figure.WorldRotation = Rotation.FromYaw( landing != null ? lens.Yaw : rider.StockController.EyeAngles.yaw );
	}

	void UpdateWorkGrid()
	{
		var builder = Builder.Current;
		bool buildingOnLevel = builder.IsValid() && builder.Building && builder.WorkHeight != null;
		if ( !buildingOnLevel || WorkGridCentre( builder, builder.WorkHeight.Value ) is not Vector3 centre )
		{
			workGrid?.Hide();
			return;
		}
		workGrid ??= new( Props );
		workGrid.Show( course, centre, builder.WorkHeight.Value, lens.Distance );
	}

	Vector3? WorkGridCentre( Builder builder, float level )
	{
		var pieces = builder.PreviewPieces;
		if ( pieces.Count == 0 )
		{
			var aim = AimAtLevel( level );
			return aim.Hit ? aim.Point : null;
		}
		var sum = Vector3.Zero;
		foreach ( var piece in pieces ) sum += piece.Position;
		return sum / pieces.Count;
	}

	void UpdateHint( bool control )
	{
		var builder = Builder.Current;
		if ( !control || !builder.IsValid() )
		{
			hints.Clear();
			return;
		}
		hints.LearnFromInput();
		if ( Dropping ) hints.ShowAlways( "Click where to land" );
		else hints.ShowUntilLearned( HintFor( builder ) );
	}

	string HintFor( Builder builder )
	{
		if ( !builder.Building ) return OverheadHints.CameraControls;
		var hint = builder.Hint ?? "";
		if ( builder.WorkHeight is float level ) return HintMemory.Join( $"Height {HeightAboveGround( builder, level ):0}", hint );
		bool structureInHand = builder.InHand is PieceKind kind && PieceInfo.Of( kind ).IsStructure;
		return structureInHand ? HintMemory.Join( hint, OverheadHints.HeightControls ) : hint;
	}

	float HeightAboveGround( Builder builder, float level )
	{
		var point = builder.PreviewPieces.Count > 0 ? builder.PreviewPieces[0].Position : goalLens.Focus;
		return course.Ground.IsSolid( point ) ? level - course.Ground.HeightAt( point ) : level;
	}
}
