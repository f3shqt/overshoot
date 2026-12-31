using Sandbox.Movement;

namespace Overshoot;

/// <summary>Speed, slopes, landings and pads for the local player, on top of the stock walking controller.
/// The rules are in <see cref="Ride"/>. This part feeds them from the scene.</summary>
public sealed partial class RiderMove : Component, PlayerController.IEvents, IScenePhysicsEvents
{
	const float JumpSpeed = 310, WalkSpeed = 170, DuckedSpeed = 90, Coyote = .1f;
	const float StepDown = 18, TopSpeed = 4000;
	/// <summary>Edges up to this height never cost speed.</summary>
	const float Lip = 3;
	const int MostSlides = 4;
	/// <summary>How far a body can rest inside a surface.</summary>
	const float Sunk = 1;
	const float SlideGap = .05f;

	readonly PadLatch latch = new();
	Rider rider;
	PlayerController pc;
	MoveModeWalk tuned;
	RideState ride = RideState.Fresh;
	/// <summary>Velocity left for the controller, and what it should have carried into the last physics step.</summary>
	Vector3 left, intent;
	Vector3 feet;
	bool tracked, wasGrounded, jumped, thrown;
	float groundTime;
	RiderView view;

	/// <summary>World velocity. On a slope the grounded runner has only the horizontal part.</summary>
	public Vector3 Velocity => pc.IsValid() && pc.Body.IsValid() ? pc.Body.Velocity : Vector3.Zero;
	/// <summary>Horizontal speed in inches per second.</summary>
	public float Speed => Velocity.WithZ( 0 ).Length;
	/// <summary>Best speed of this run. Back to zero on restart or after standing still for a few seconds.</summary>
	public float Peak { get; private set; }
	float idle;

	protected override void OnStart()
	{
		rider = GetComponent<Rider>();
		pc = GetComponent<PlayerController>();
		Tune();
	}

	/// <summary>The one place that sets up the stock controller.</summary>
	void Tune()
	{
		if ( !pc.IsValid() ) return;
		pc.ThirdPerson = false;
		pc.ToggleCameraModeButton = "";
		pc.WalkSpeed = WalkSpeed;
		pc.RunSpeed = Ride.Run;
		pc.DuckedSpeed = DuckedSpeed;
		pc.JumpSpeed = JumpSpeed;
		pc.HoldToJump = true;
		pc.CoyoteTime = Coyote;
		pc.EnableJumpBoost = false;
		pc.AirFriction = 0;
		pc.DuckDuration = .16f;
		pc.UnduckDuration = .14f;
	}

	bool Walking( out MoveModeWalk mode )
	{
		mode = pc.Mode as MoveModeWalk;
		if ( !mode.IsValid() ) return false;
		if ( tuned == mode ) return true;
		tuned = mode;
		mode.EnableAirStrafing = true;
		mode.EnableBunnyHopping = true;
		mode.JumpMomentumRetention = 1;
		mode.AirAcceleration = Ride.AirAcceleration;
		mode.AirSpeedCap = Ride.AirCap;
		mode.GroundAcceleration = Ride.Acceleration;
		mode.StopSpeed = Ride.StopSpeed;
		mode.MaxVelocity = TopSpeed;
		mode.StepDownHeight = StepDown;
		return true;
	}

	protected override void OnUpdate()
	{
		if ( !rider.IsValid() || !pc.IsValid() ) return;
		// Local helpers live on their own objects so that nothing here is ever sent over the network.
		if ( !pc.Renderer.IsValid() ) pc.Renderer = Avatar.Create( GameObject, rider.Network.Owner );
		if ( IsProxy ) return;
		if ( !view.IsValid() ) view = RiderView.Attach( rider );
		Watch();
		var session = Session.Current;
		if ( session.IsValid() && session.Control && !BuildView.Overhead )
		{
			if ( Input.Pressed( "SetStart" ) ) SetStart();
			if ( Input.Pressed( "Restart" ) )
			{
				Return();
				sinceReturn = 0;
			}
			else if ( checkpoint != null && Input.Down( "Restart" ) && sinceReturn > HoldToRestart ) Restart();
		}
		float speed = Speed;
		Peak = MathF.Max( Peak, speed );
		idle = speed > 60 ? 0 : idle + Time.Delta;
		if ( idle > 4 ) Peak = 0;
	}

	protected override void OnDestroy()
	{
		if ( watched != null ) watched.Applied -= OnApplied;
		if ( view.IsValid() ) view.GameObject.Destroy();
	}

	void Forget()
	{
		latch.Clear();
		ride = RideState.Fresh;
		tracked = wasGrounded = jumped = false;
		groundTime = 0;
	}

	protected override void OnFixedUpdate()
	{
		if ( IsProxy || !rider.IsValid() || !pc.IsValid() || !pc.Body.IsValid() ) return;
		if ( !pc.Body.MotionEnabled || !Walking( out var mode ) )
		{
			Forget();
			return;
		}
		if ( Recover() ) return;
		Race( Time.Delta );
		Step( mode, Time.Delta );
		Remember();
	}

	void Step( MoveModeWalk mode, float dt )
	{
		if ( dt <= 0 ) return;
		var body = pc.Body;
		var now = WorldPosition;
		var v = body.Velocity;
		bool grounded = pc.IsOnGround;
		if ( grounded && pc.GroundIsDynamic )
		{
			// Standing on something that moves. The stock controller already handles that well.
			Forget();
			mode.Friction = Ride.Grip;
			return;
		}
		// Someone else moved us. Never sweep pads or restore speed across that.
		if ( tracked && (now - feet).Length > MathF.Max( intent.Length, v.Length ) * dt * 1.6f + 48 ) Forget();

		var flat = v.WithZ( 0 );
		var normal = grounded ? pc.GroundNormal : Vector3.Up;
		bool landed = grounded && !wasGrounded;
		if ( tracked ) flat = Restore( flat, normal, grounded, landed, dt, ref v, ref now );
		if ( landed )
		{
			ride.Normal = normal;
			ride.SinceClimb = 1000;
			ride.Grace = Ride.LandGrace( tracked ? -intent.z : 0 );
			thrown = false;
			pc.CoyoteTime = Coyote;
		}

		groundTime = grounded ? groundTime + dt : 0;
		mode.Friction = Ride.Grip;
		mode.StepDownHeight = StepDown;
		if ( grounded )
		{
			if ( tracked && wasGrounded ) flat = Ride.Hold( flat, left.WithZ( 0 ).Length );
			bool crouch = pc.IsDucking || pc.UseInputControls && Input.Down( "Duck" );
			flat = Ride.Ground( ref ride, flat, normal, pc.WishVelocity.WithZ( 0 ), crouch, dt, out float friction );
			mode.Friction = friction;
			// A fast descent drops more than one stock step in a tick. Stay on it.
			mode.StepDownHeight = Math.Clamp( -Ride.Grade( flat, normal ) * flat.Length * dt + 4, StepDown, 48 );
			v = flat;
		}
		else v = flat.WithZ( v.z );

		bool airborne = !grounded;
		airborne |= Press( tracked ? feet : now, now, normal, grounded, dt, ref v );
		if ( !airborne && Lift( now, normal, dt, ref v ) ) airborne = true;

		if ( body.Velocity != v ) body.Velocity = v;
		left = intent = v;
		feet = now;
		wasGrounded = !airborne;
		tracked = true;
		jumped = false;
	}

	/// <summary>Give back speed that a seam, a plate edge or the touchdown took.</summary>
	Vector3 Restore( Vector3 flat, Vector3 normal, bool grounded, bool landed, float dt, ref Vector3 v, ref Vector3 now )
	{
		if ( landed )
		{
			var land = Ride.Land( intent - Vector3.Up * (Ride.Gravity * dt * .5f), normal );
			return land.Length > flat.Length && Clear( now, land, 8, true ) ? land : flat;
		}
		if ( Ride.Lost( intent, flat ) )
		{
			if ( !grounded && Slid( dt, out var end ) is var slid && Ride.Lost( slid, flat ) )
			{
				WorldPosition = now = end;
				v.z = slid.z - Ride.Gravity * dt;
				return slid.WithZ( 0 );
			}
			var want = intent.WithZ( 0 );
			float path = want.Length * dt;
			if ( Clear( feet, want, path + 6, grounded ) )
			{
				// Still behind the edge: put the feet on top of it.
				if ( (now - feet).WithZ( 0 ).Length < path * .5f && !pc.TraceBody( now, now + Vector3.Up * Lip, 1, 1 ).Hit )
				{
					now += Vector3.Up * Lip;
					WorldPosition = now;
				}
				flat = want;
			}
		}
		if ( grounded || !wasGrounded || jumped ) return flat;

		// The ground ended or let go during the last step.
		var climb = Ride.Lip( ride );
		var launch = Ride.Launch( left, ride.Normal, climb );
		if ( launch.Length >= Ride.LiftSpeed && launch.z >= Ride.LiftRise )
		{
			if ( v.z < launch.z - Ride.Gravity * dt && Drop( now, 0, Lip ) < -Lip )
			{
				v.z = launch.z;
				return launch.WithZ( 0 );
			}
		}
		else if ( v.z > 40 && Drop( now, 0, 8 ) > -8 ) v.z = 0; // Kicked up by an edge.
		return flat;
	}

	/// <summary>Where the last step should have ended, and how fast, sliding along the surfaces in the way. The physics
	/// step sometimes catches on the seam between two hulls of a surf bank. A sweep only meets their outsides.</summary>
	Vector3 Slid( float dt, out Vector3 end )
	{
		Vector3 v = intent, slid = default;
		end = feet;
		for ( int i = 0; i < MostSlides && dt > 0; i++ )
		{
			var hit = pc.TraceBody( end, end + v * dt, 1, 1 );
			if ( hit.StartedSolid )
			{
				end += hit.Normal * Sunk;
				continue;
			}
			end = hit.EndPosition + hit.Normal * SlideGap;
			if ( !hit.Hit ) return v;
			v = Ride.Clip( v, hit.Normal );
			dt *= 1 - hit.Fraction;
			slid = v;
		}
		return slid;
	}

	/// <summary>Strips, jump pads, launch pads and rebound plates. True when they throw the rider off the ground.</summary>
	bool Press( Vector3 from, Vector3 to, Vector3 normal, bool grounded, float dt, ref Vector3 v )
	{
		var course = Session.Current?.Course;
		if ( course == null ) return false;
		var box = pc.BodyBox( 1, 1 );
		var real = grounded ? Ride.Surface( v, normal ) : v;
		if ( !latch.Step( course, from + box.Center, to + box.Center, Rotation.Identity, box.Size / 2, dt, ref real, out var kind ) ) return false;
		bool launch = Pads.Launches( kind );
		var sound = Sound.Play( launch ? "sounds/factory/switch.sound" : "sounds/factory/clamp.sound", to );
		if ( !launch && sound.IsValid() ) sound.Volume *= .4f;
		ride.Grace = Ride.GraceLong;
		// A strip on a wall also takes the rider off the floor. One on a walkable ramp never does.
		bool steep = real.z > 140 && real.z > real.WithZ( 0 ).Length * 1.05f;
		if ( grounded && !launch && !steep )
		{
			v = real.WithZ( 0 );
			return false;
		}
		v = real;
		if ( !launch && !grounded ) return false;
		// Without this the ground takes the lift away again in the same step. No late jump on top of a pad.
		pc.PreventGrounding( .2f );
		pc.CoyoteTime = 0;
		thrown = true;
		return true;
	}

	/// <summary>Leave a ramp at its lip with the speed and angle it gave.</summary>
	bool Lift( Vector3 now, Vector3 normal, float dt, ref Vector3 v )
	{
		var climb = Ride.Lip( ride );
		if ( climb.z > .999f ) return false;
		var launch = Ride.Launch( v, normal, climb );
		if ( launch.Length < Ride.LiftSpeed || launch.z < Ride.LiftRise ) return false;
		var way = launch.WithZ( 0 );
		float speed = way.Length;
		way /= speed;
		float edge = pc.BodyBox( 1, 1 ).Size.x / 2 * (MathF.Abs( way.x ) + MathF.Abs( way.y ));
		float grade = launch.z / speed, near = edge + speed * dt;
		if ( !Ride.Leaves( launch, Drop( now + way * near, near * grade + 24, 40 ), Drop( now + way * (near + 40), (near + 40) * grade + 24, 40 ), dt ) ) return false;
		v = launch;
		pc.PreventGrounding( .1f );
		return true;
	}

	SceneTrace Probe( BBox box, Vector3 from, Vector3 to ) =>
		Scene.Trace.Box( box, from, to ).IgnoreGameObjectHierarchy( GameObject ).WithoutTags( "player", "trigger" );

	/// <summary>Height of the ground at a point relative to it. A long way down when there is none, a long way up inside a wall.</summary>
	float Drop( Vector3 at, float up, float down )
	{
		var hit = Probe( new BBox( new Vector3( -4, -4, 0 ), new Vector3( 4, 4, 2 ) ), at + Vector3.Up * (up + 1), at - Vector3.Up * (down + 1) ).Run();
		return hit.StartedSolid ? 1000 : hit.Hit ? hit.EndPosition.z - at.z : -1000;
	}

	/// <summary>Nothing taller than a small lip is in the way. A walkable ramp does not count when grounded.</summary>
	bool Clear( Vector3 from, Vector3 along, float distance, bool ramps )
	{
		from += Vector3.Up * Lip;
		var hit = pc.TraceBody( from, from + along.Normal * distance, 1, .95f );
		return !hit.StartedSolid && (!hit.Hit || ramps && hit.Normal.z > .7f);
	}

	/// <summary>Input is settled here. The controller may or may not have run its own part already.</summary>
	void IScenePhysicsEvents.PrePhysicsStep()
	{
		if ( IsProxy || !tracked || !pc.IsValid() || !pc.Body.IsValid() ) return;
		var v = pc.Body.Velocity;
		intent = v != left ? v : Ride.Native( v, pc.WishVelocity.WithZ( 0 ), pc.IsOnGround, tuned.IsValid() ? tuned.Friction : Ride.Grip, Time.Delta );
	}

	void PlayerController.IEvents.OnJumped()
	{
		if ( IsProxy || !pc.IsValid() || !pc.Body.IsValid() ) return;
		// A jump timed on a climb keeps the climb. The stock jump only knows about flat ground.
		if ( tracked && wasGrounded && !thrown ) pc.Body.Velocity += Vector3.Up * Ride.JumpLift( left, Ride.Lip( ride ) );
		jumped = true;
	}
}
