using Sandbox.Movement;

namespace Overshoot;

public sealed partial class RiderMovement : Component, PlayerController.IEvents, IScenePhysicsEvents
{
	const float CoyoteSeconds = .1f;
	const float StepDownHeight = 18, MaxStepDownHeight = 48, StepDownMargin = 4;
	const float HarmlessEdgeHeight = 3;
	const float MinKickSpeed = 40, KickSearchDepth = 8;
	const float LandingClearance = 8, EdgeClearance = 6;
	const float TeleportSpeedFactor = 1.6f, TeleportSlack = 48;
	const float MinStripLiftSpeed = 140, MinStripLiftGrade = 1.05f;
	const float PadUngroundedSeconds = .2f, LipUngroundedSeconds = .1f;
	const float LipSearchLength = 40, LipSearchUp = 24, LipSearchDown = 40;
	const float MovingSpeed = 60, PeakIdleSeconds = 4;

	readonly PadLatch padLatch = new();
	Rider rider;
	PlayerController stockController;
	MoveModeWalk tunedWalkMode;
	RiderCamera riderCamera;
	MovementState movementState = new();
	Vector3 velocityAfterStep, expectedVelocity, feetAfterStep;
	bool hasPreviousStep, wasGrounded, jumpedSinceStep, thrownByPad;
	float groundedSeconds;
	float idleSeconds;

	public float Speed => stockController.IsValid() && stockController.Body.IsValid() ? stockController.Body.Velocity.WithZ( 0 ).Length : 0;
	public float Peak { get; private set; }

	bool OwnsStockController => !IsProxy && stockController.IsValid();
	bool OwnsBody => OwnsStockController && stockController.Body.IsValid();
	bool WantsToCrouch => stockController.IsDucking || stockController.UseInputControls && Input.Down( "Duck" );
	BBox BodyBox => stockController.BodyBox( 1, 1 );

	protected override void OnStart()
	{
		rider = GetComponent<Rider>();
		stockController = GetComponent<PlayerController>();
		if ( stockController.IsValid() ) TuneStockController();
	}

	void TuneStockController()
	{
		stockController.ThirdPerson = false;
		stockController.ToggleCameraModeButton = "";
		stockController.WalkSpeed = 170;
		stockController.RunSpeed = MovementRules.SprintSpeed;
		stockController.DuckedSpeed = 90;
		stockController.JumpSpeed = 310;
		stockController.HoldToJump = true;
		stockController.EnableJumpBoost = false;
		stockController.AirFriction = 0;
		stockController.DuckDuration = .16f;
		stockController.UnduckDuration = .14f;
		AllowCoyoteJump();
	}

	void TuneWalkMode( MoveModeWalk walkMode )
	{
		walkMode.EnableAirStrafing = true;
		walkMode.EnableBunnyHopping = true;
		walkMode.JumpMomentumRetention = 1;
		walkMode.AirAcceleration = MovementRules.AirAcceleration;
		walkMode.AirSpeedCap = MovementRules.AirSpeedCap;
		walkMode.GroundAcceleration = MovementRules.GroundAcceleration;
		walkMode.StopSpeed = MovementRules.StopSpeed;
		walkMode.MaxVelocity = 4000;
		walkMode.StepDownHeight = StepDownHeight;
		tunedWalkMode = walkMode;
	}

	void AllowCoyoteJump() => stockController.CoyoteTime = CoyoteSeconds;
	void ForbidCoyoteJump() => stockController.CoyoteTime = 0;

	protected override void OnUpdate()
	{
		if ( !rider.IsValid() || !stockController.IsValid() ) return;
		if ( !stockController.Renderer.IsValid() ) stockController.Renderer = Avatar.Create( GameObject, rider.Network.Owner );
		if ( IsProxy ) return;
		if ( !riderCamera.IsValid() ) riderCamera = RiderCamera.Attach( rider );
		WatchCurrentCourse();
		HandleRunKeys();
		TrackPeak();
	}

	void HandleRunKeys()
	{
		var session = Session.Current;
		if ( !session.IsValid() || !session.Control || session.View.Overhead ) return;
		if ( Input.Pressed( "SetStart" ) ) SetStart();
		if ( Input.Pressed( "Restart" ) ) Restart();
	}

	void TrackPeak()
	{
		Peak = MathF.Max( Peak, Speed );
		idleSeconds = Speed > MovingSpeed ? 0 : idleSeconds + Time.Delta;
		if ( idleSeconds > PeakIdleSeconds ) Peak = 0;
	}

	void ResetPeak() => Peak = idleSeconds = 0;

	protected override void OnDestroy()
	{
		StopWatchingCourse();
		if ( riderCamera.IsValid() ) riderCamera.GameObject.Destroy();
	}

	void ForgetMotion()
	{
		padLatch.Clear();
		movementState = new();
		hasPreviousStep = wasGrounded = jumpedSinceStep = false;
		groundedSeconds = 0;
	}

	protected override void OnFixedUpdate()
	{
		if ( !rider.IsValid() || !OwnsBody ) return;
		var walkMode = stockController.Mode as MoveModeWalk;
		if ( !stockController.Body.MotionEnabled || !walkMode.IsValid() )
		{
			ForgetMotion();
			return;
		}
		if ( walkMode != tunedWalkMode ) TuneWalkMode( walkMode );
		if ( NeedsRescue )
		{
			Rescue();
			return;
		}
		Step( walkMode, Time.Delta );
		TrackSafeFooting();
	}

	void Step( MoveModeWalk walkMode, float stepSeconds )
	{
		if ( stepSeconds <= 0 ) return;
		walkMode.Friction = MovementRules.GripFriction;
		bool grounded = stockController.IsOnGround;
		bool onMovingObject = grounded && stockController.GroundIsDynamic;
		if ( onMovingObject )
		{
			ForgetMotion();
			return;
		}
		if ( WasTeleported( stepSeconds ) ) ForgetMotion();

		walkMode.StepDownHeight = StepDownHeight;
		groundedSeconds = grounded ? groundedSeconds + stepSeconds : 0;
		var velocity = grounded ? RunOnGround( walkMode, stepSeconds ) : FlyThroughAir( stepSeconds );
		velocity = ApplyPads( velocity, grounded, stepSeconds );

		bool airborne = !grounded || thrownByPad;
		var launch = movementState.LaunchVelocity( velocity );
		if ( !airborne && RunsOffLip( launch, stepSeconds ) )
		{
			velocity = launch;
			stockController.PreventGrounding( LipUngroundedSeconds );
			airborne = true;
		}

		if ( stockController.Body.Velocity != velocity ) stockController.Body.Velocity = velocity;
		velocityAfterStep = expectedVelocity = velocity;
		feetAfterStep = WorldPosition;
		wasGrounded = !airborne;
		hasPreviousStep = true;
		jumpedSinceStep = false;
	}

	bool WasTeleported( float stepSeconds )
	{
		float fastestSpeed = MathF.Max( expectedVelocity.Length, stockController.Body.Velocity.Length );
		float moved = (WorldPosition - feetAfterStep).Length;
		return hasPreviousStep && moved > fastestSpeed * stepSeconds * TeleportSpeedFactor + TeleportSlack;
	}

	Vector3 RunOnGround( MoveModeWalk walkMode, float stepSeconds )
	{
		var normal = stockController.GroundNormal;
		var horizontal = stockController.Body.Velocity.WithZ( 0 );
		if ( wasGrounded )
		{
			horizontal = RestoreSpeedLostToEdge( horizontal, stepSeconds );
			horizontal = MovementRules.CapSpeedGain( horizontal, velocityAfterStep.WithZ( 0 ).Length );
		}
		else horizontal = Land( horizontal, normal, stepSeconds );

		var step = movementState.AdvanceOnGround( horizontal, normal, stockController.WishVelocity.WithZ( 0 ), WantsToCrouch, stepSeconds );
		walkMode.Friction = step.Friction;
		walkMode.StepDownHeight = StepDownHeightFor( step.Horizontal, normal, stepSeconds );
		return step.Horizontal;
	}

	static float StepDownHeightFor( Vector3 horizontal, Vector3 normal, float stepSeconds )
	{
		float descent = -MovementRules.Grade( horizontal, normal ) * horizontal.Length * stepSeconds;
		return Math.Clamp( descent + StepDownMargin, StepDownHeight, MaxStepDownHeight );
	}

	Vector3 Land( Vector3 horizontal, Vector3 normal, float stepSeconds )
	{
		movementState.Land( normal, hasPreviousStep ? -expectedVelocity.z : 0 );
		thrownByPad = false;
		AllowCoyoteJump();
		if ( !hasPreviousStep ) return horizontal;

		var impact = expectedVelocity - Vector3.Up * (MovementRules.Gravity * stepSeconds * .5f);
		var landed = MovementRules.HorizontalAfterLanding( impact, normal );
		bool landingLostSpeed = landed.Length > horizontal.Length;
		return landingLostSpeed && IsClearOrWalkable( WorldPosition, landed, LandingClearance ) ? landed : horizontal;
	}

	Vector3 FlyThroughAir( float stepSeconds )
	{
		var velocity = stockController.Body.Velocity;
		if ( !hasPreviousStep ) return velocity;
		velocity = RestoreSpeedLostToEdge( velocity, stepSeconds );
		bool ranOffGround = wasGrounded && !jumpedSinceStep;
		return ranOffGround ? CorrectTakeoff( velocity, stepSeconds ) : velocity;
	}

	Vector3 RestoreSpeedLostToEdge( Vector3 velocity, float stepSeconds )
	{
		if ( !MovementRules.LostSpeedUnexpectedly( expectedVelocity, velocity ) ) return velocity;
		var expected = expectedVelocity.WithZ( 0 );
		float expectedDistance = expected.Length * stepSeconds;
		float clearDistance = expectedDistance + EdgeClearance;
		bool onlyEdgeInTheWay = stockController.IsOnGround
			? IsClearOrWalkable( feetAfterStep, expected, clearDistance )
			: IsClear( feetAfterStep, expected, clearDistance );
		if ( !onlyEdgeInTheWay ) return velocity;
		bool stuckBehindEdge = (WorldPosition - feetAfterStep).WithZ( 0 ).Length < expectedDistance * .5f;
		if ( stuckBehindEdge ) StepOntoEdge();
		return expected.WithZ( velocity.z );
	}

	void StepOntoEdge()
	{
		var onEdge = WorldPosition + Vector3.Up * HarmlessEdgeHeight;
		if ( !stockController.TraceBody( WorldPosition, onEdge, 1, 1 ).Hit ) WorldPosition = onEdge;
	}

	Vector3 CorrectTakeoff( Vector3 velocity, float stepSeconds )
	{
		var launch = movementState.LaunchVelocity( velocityAfterStep );
		if ( MovementRules.IsLaunch( launch ) )
		{
			bool lostClimb = velocity.z < launch.z - MovementRules.Gravity * stepSeconds;
			return lostClimb && !HasGroundWithin( HarmlessEdgeHeight ) ? launch : velocity;
		}
		bool kickedUpByEdge = velocity.z > MinKickSpeed && HasGroundWithin( KickSearchDepth );
		return kickedUpByEdge ? velocity.WithZ( 0 ) : velocity;
	}

	bool HasGroundWithin( float depth ) => GameObject.GroundOffset( WorldPosition, 0, depth ) >= -depth;

	Vector3 ApplyPads( Vector3 velocity, bool grounded, float stepSeconds )
	{
		if ( Course is not { } course ) return velocity;
		var previousFeet = hasPreviousStep ? feetAfterStep : WorldPosition;
		var body = BodyBox;
		var padVelocity = grounded ? MovementRules.AlongSurface( velocity, stockController.GroundNormal ) : velocity;
		bool padFired = padLatch.Step( course, previousFeet + body.Center, WorldPosition + body.Center, Rotation.Identity,
			body.Size / 2, stepSeconds, ref padVelocity, out var pad );
		if ( !padFired ) return velocity;

		bool launches = Pads.Launches( pad );
		PlayPadSound( launches );
		movementState.GrantLongestGrace();
		if ( launches || grounded && IsStripLift( padVelocity ) )
		{
			ThrowOffGround();
			return padVelocity;
		}
		return grounded ? padVelocity.WithZ( 0 ) : padVelocity;
	}

	static bool IsStripLift( Vector3 velocity ) =>
		velocity.z > MinStripLiftSpeed && velocity.z > velocity.WithZ( 0 ).Length * MinStripLiftGrade;

	void PlayPadSound( bool launches )
	{
		var sound = Sound.Play( launches ? "sounds/factory/switch.sound" : "sounds/factory/clamp.sound", WorldPosition );
		if ( !launches && sound.IsValid() ) sound.Volume *= .4f;
	}

	void ThrowOffGround()
	{
		stockController.PreventGrounding( PadUngroundedSeconds );
		ForbidCoyoteJump();
		thrownByPad = true;
	}

	bool RunsOffLip( Vector3 launch, float stepSeconds )
	{
		if ( !MovementRules.IsLaunch( launch ) ) return false;
		var horizontal = launch.WithZ( 0 );
		float speed = horizontal.Length;
		var direction = horizontal / speed;
		float grade = launch.z / speed;
		float leadingEdge = BodyBox.Size.x / 2 * (MathF.Abs( direction.x ) + MathF.Abs( direction.y ));
		float ahead = leadingEdge + speed * stepSeconds, beyond = ahead + LipSearchLength;
		return MovementRules.GroundDropsAway( launch, GroundOffsetAhead( direction, ahead, grade ), GroundOffsetAhead( direction, beyond, grade ), stepSeconds );
	}

	float GroundOffsetAhead( Vector3 direction, float distance, float grade ) =>
		GameObject.GroundOffset( WorldPosition + direction * distance, distance * grade + LipSearchUp, LipSearchDown );

	bool IsClear( Vector3 feet, Vector3 direction, float distance )
	{
		var hit = TraceAboveEdges( feet, direction, distance );
		return !hit.StartedSolid && !hit.Hit;
	}

	bool IsClearOrWalkable( Vector3 feet, Vector3 direction, float distance )
	{
		var hit = TraceAboveEdges( feet, direction, distance );
		return !hit.StartedSolid && (!hit.Hit || MovementRules.IsWalkable( hit.Normal ));
	}

	SceneTraceResult TraceAboveEdges( Vector3 feet, Vector3 direction, float distance )
	{
		var from = feet + Vector3.Up * HarmlessEdgeHeight;
		return stockController.TraceBody( from, from + direction.Normal * distance, 1, .95f );
	}

	void IScenePhysicsEvents.PrePhysicsStep()
	{
		if ( !OwnsBody || !hasPreviousStep ) return;
		var velocity = stockController.Body.Velocity;
		bool stockControllerAlreadyStepped = velocity != velocityAfterStep;
		expectedVelocity = stockControllerAlreadyStepped ? velocity : PredictStockStep( velocity );
	}

	Vector3 PredictStockStep( Vector3 velocity )
	{
		var wish = stockController.WishVelocity.WithZ( 0 );
		if ( !stockController.IsOnGround ) return MovementRules.PredictStockAirStep( velocity, wish, Time.Delta );
		float friction = tunedWalkMode.IsValid() ? tunedWalkMode.Friction : MovementRules.GripFriction;
		return MovementRules.PredictStockGroundStep( velocity, wish, friction, Time.Delta );
	}

	void PlayerController.IEvents.OnJumped()
	{
		if ( !OwnsBody ) return;
		if ( wasGrounded ) stockController.Body.Velocity += Vector3.Up * MovementRules.JumpLift( velocityAfterStep, movementState.LipNormal );
		jumpedSinceStep = true;
	}
}
