namespace Overshoot;

/// <summary>Local component beside Builder. Owns the overhead camera: a free look down on the course while the rider
/// stands where they were. Building itself stays with <see cref="Builder"/>, which reads its aim from <see cref="BuildView"/>.</summary>
public sealed class OverheadEditor : Component, ICameraModifier
{
	const float GlideTime = .35f, Quick = 14, Slow = 5, Reach = 60000;
	const string Learned = "overshoot/overhead.json", Between = "   ·   ";
	const string First = "WASD  Move   ·   Wheel  Zoom   ·   Middle mouse  Turn";

	public static OverheadEditor Current { get; private set; }
	/// <summary>One line for the HUD while overhead. Empty when there is nothing worth saying.</summary>
	public string Hint { get; private set; } = "";
	/// <summary>The next click puts the rider down.</summary>
	public bool Dropping { get; private set; }
	/// <summary>Set by the bar: the mouse is on the interface.</summary>
	internal static bool OverPanel { get; set; }

	/// <summary>After the rider's own view, vehicles and everything else.</summary>
	int ICameraModifier.CameraOrder => 300;

	bool active;
	/// <summary>0 is the rider's eyes, 1 is overhead.</summary>
	float blend;
	/// <summary>Where the camera is, and where it is going.</summary>
	OverheadLens now, goal;
	float rate = Quick, lift, lastDistance = 1500, lastPitch = 48;
	Vector3 eye;
	Rotation look;
	Course course;
	RealTimeUntil landing;
	bool waiting;
	string keep = "";

	CameraComponent lens;
	Fog fog;
	float fovWas;
	CameraComponent.Axis axisWas;
	Vector2 fogWas, fogSet;

	GameObject props, figure;
	WorkGrid plane;
	HintMemory lessons;
	string shown = "";
	RealTimeUntil nextLesson;

	protected override void OnEnabled() => Current = this;

	protected override void OnStart()
	{
		Dictionary<string, int> saved = null;
		try { saved = FileSystem.Data.ReadJsonOrDefault<Dictionary<string, int>>( Learned, null ); }
		catch ( Exception ) { /* The hints simply come back. */ }
		lessons = new( saved );
		FriendTags.Create( GameObject );
	}

	protected override void OnDisabled() => Release();

	protected override void OnDestroy()
	{
		Release();
		if ( Current == this ) Current = null;
	}

	// ---- in and out

	public void Enter()
	{
		var session = Session.Current;
		if ( active || !session.IsValid() || !session.Control || !session.Local.IsValid() || !session.Camera.IsValid() ) return;
		waiting = false;
		var rider = session.Local;
		if ( rider.Vehicle.IsValid() ) { session.Notify( "Get out of the buggy first" ); return; }
		if ( !rider.Controller.IsOnGround )
		{
			// Most jumps are over in a moment. Anyone still falling after that is told why nothing happened.
			waiting = true;
			landing = 1;
			return;
		}

		course = session.Course;
		if ( blend <= 0 ) Borrow( session.Camera );
		var from = session.Camera.WorldTransform;
		var aim = Aiming.Cast( course, from.Position, from.Rotation.Forward, 3000, p => p.Info.Structure );
		var flat = Rotation.FromYaw( rider.Controller.EyeAngles.yaw ).Forward;
		var focus = aim.Hit ? aim.Point : rider.WorldPosition + flat * 500;
		goal = new OverheadLens( focus, rider.Controller.EyeAngles.yaw, lastPitch, lastDistance ).Within( course.Ground.Extent );
		now = goal;
		rate = Quick;
		lift = 0;
		active = true;
		OverPanel = Dropping = false;
		BuildView.Overhead = true;
		BuildView.Free = false;
		Mouse.Visibility = MouseVisibility.Visible;
		Pose();
		Point();
	}

	/// <summary>Escape comes here too. It first takes back a drop that was not placed yet.</summary>
	public void Exit()
	{
		if ( Dropping ) { StopDropping(); return; }
		Leave();
	}

	/// <summary>Back to the rider, whatever was going on.</summary>
	public void Leave()
	{
		if ( Dropping ) StopDropping();
		if ( !active ) return;
		active = false;
		lastDistance = goal.Distance;
		lastPitch = goal.Pitch;
		if ( Builder.Current.IsValid() ) Builder.Current.WorkHeight = null;
		BuildView.Overhead = false;
		// Clicks count again once the camera is home.
		BuildView.Free = false;
		Mouse.Visibility = MouseVisibility.Auto;
		Hint = shown = "";
		plane?.Hide();
	}

	/// <summary>Everything back at once, for a world that is gone.</summary>
	void Release()
	{
		if ( active ) Leave();
		waiting = false;
		if ( blend > 0 || lens.IsValid() ) Settle();
	}

	void Settle()
	{
		blend = 0;
		BuildView.Free = true;
		GiveBack();
		if ( figure.IsValid() ) figure.Enabled = false;
	}

	void Borrow( CameraComponent camera )
	{
		lens = camera;
		fovWas = camera.FieldOfView;
		axisWas = camera.FovAxis;
		fog = camera.GetComponent<Fog>();
		if ( fog.IsValid() ) fogSet = fogWas = fog.DistanceRange;
	}

	/// <summary>Only undo what is still ours. A new world may have set up its own air in the meantime.</summary>
	void GiveBack()
	{
		if ( fog.IsValid() && fog.DistanceRange == fogSet ) fog.DistanceRange = fogWas;
		if ( lens.IsValid() && Session.Current?.Course == course )
		{
			lens.FieldOfView = fovWas;
			lens.FovAxis = axisWas;
		}
		fog = null;
		lens = null;
	}

	// ---- dropping in

	/// <summary>The bar's button. The mouse is on the bar at that moment, so the next click in the world picks the spot.</summary>
	public void StartDropping()
	{
		if ( !active || Dropping ) return;
		var builder = Builder.Current;
		// Put the part away meanwhile, so that Escape means this and nothing else.
		keep = builder.IsValid() ? builder.HeldItem : "";
		builder?.PutAway();
		Dropping = true;
	}

	void StopDropping()
	{
		Dropping = false;
		if ( keep.Length > 0 ) Builder.Current?.Take( keep );
		keep = "";
	}

	/// <summary>Put the rider at the mouse and go back to them.</summary>
	void Drop()
	{
		var session = Session.Current;
		if ( Spot() is not Vector3 feet ) { session.Notify( "No room to stand there" ); return; }
		session.Local.Move?.Place( feet, now.Yaw );
		Leave();
	}

	Vector3? Spot()
	{
		var aim = Under();
		return aim.Hit ? Landing.Find( course, aim.Point, Empty ) : null;
	}

	/// <summary>Rocks, trees, vehicles and friends are only in the scene.</summary>
	bool Empty( Vector3 feet )
	{
		var body = new BBox( feet + new Vector3( -16, -16, 1 ), feet + new Vector3( 16, 16, 72 ) );
		if ( Scene.GetAll<Rider>().Any( r => r != Session.Current.Local && r.Controller.IsValid() && Solids.Touch( r.Body, body ) ) ) return false;
		var middle = feet + Vector3.Up * 46;
		var hit = Scene.Trace.Box( new Vector3( 30, 30, 50 ), middle, middle + Vector3.Up ).WithoutTags( "player", "trigger", "piece" ).Run();
		return !hit.Hit && !hit.StartedSolid;
	}

	Aim Under() => Aiming.Cast( course, BuildView.Cursor.Position, BuildView.Cursor.Forward, Reach, p => p.Info.Structure );

	/// <summary>Glide to a friend: what they look at from above, or where they stand.</summary>
	public void Visit( RiderPresence friend )
	{
		if ( !active || !friend.IsValid() ) return;
		var at = friend.State.Overhead && friend.State.Look is Vector3 point ? point : friend.WorldPosition;
		goal = (goal with { Focus = at, Distance = MathF.Min( goal.Distance, 1800 ) }).Within( course.Ground.Extent );
		rate = Slow;
	}

	// ---- every frame

	protected override void OnUpdate()
	{
		var session = Session.Current;
		bool here = session.IsValid() && !session.AtTitle && !session.Busy && session.Local.IsValid() && session.Local.Controller.IsValid() && session.Camera.IsValid() && session.Course != null;
		if ( !here || session.Course != course && (active || blend > 0) )
		{
			Release();
			return;
		}
		blend = Math.Clamp( blend + (active ? 1 : -1) * Time.Delta / GlideTime, 0, 1 );
		if ( !active )
		{
			if ( blend <= 0 && lens.IsValid() ) Settle();
			if ( session.Control && Input.Pressed( "Overhead" ) ) Enter();
			else if ( waiting ) Wait( session );
			Figure( session.Local, null );
			return;
		}
		if ( session.Local.Vehicle.IsValid() ) { Leave(); return; }

		bool control = session.Control;
		if ( control && Input.Pressed( "Overhead" ) ) { Leave(); return; }
		bool orbiting = control && Input.Down( "Orbit" );
		if ( control ) Steer( orbiting );
		Follow();
		now = now.Toward( goal, rate, RealTime.Delta );
		Pose();
		Point();
		BuildView.Free = control && blend >= 1 && !orbiting && !OverPanel && !Dropping;

		Vector3? spot = null;
		if ( control && blend >= 1 && !orbiting && !OverPanel )
		{
			if ( Dropping )
			{
				spot = Spot();
				if ( Input.Pressed( "Attack2" ) ) StopDropping();
				else if ( Input.Pressed( "Attack1" ) ) { Drop(); if ( !active ) return; }
			}
			// Space, not T. T restarts the run on foot, so here it would sound like going back to the start.
			else if ( Input.Pressed( "Jump" ) )
			{
				Drop();
				// The same key must not make them hop on arrival.
				if ( !active ) { Input.Clear( "Jump" ); return; }
			}
			if ( !Dropping && Input.Down( "Duck" ) && Input.MouseWheel.y != 0 ) Raise( Input.MouseWheel.y > 0 ? 1 : -1 );
		}
		Figure( session.Local, spot );
		Plane();
		Say( control );
	}

	void Wait( Session session )
	{
		if ( session.Local.Controller.IsOnGround ) { Enter(); return; }
		if ( !landing ) return;
		waiting = false;
		session.Notify( "Land first" );
	}

	void Steer( bool orbiting )
	{
		var before = goal;
		var move = Input.AnalogMove;
		if ( !move.IsNearlyZero() ) goal = goal.Pan( move, RealTime.Delta );
		if ( orbiting ) goal = goal.Orbit( Mouse.Delta * (1080 / MathF.Max( 1, Screen.Height )) );
		// E and the right arrow look further right, as turning your head would.
		if ( Input.Pressed( "CameraMode" ) || Input.Keyboard.Pressed( "LEFTARROW" ) ) goal = goal.Turn( 1 );
		if ( Input.Pressed( "Use" ) || Input.Keyboard.Pressed( "RIGHTARROW" ) ) goal = goal.Turn( -1 );
		float wheel = Input.MouseWheel.y;
		if ( wheel != 0 && !OverPanel && !Input.Down( "Duck" ) )
		{
			var aim = Under();
			goal = goal.Zoom( aim.Hit ? aim.Point : goal.Focus, Math.Clamp( wheel, -4, 4 ) );
		}
		if ( goal == before ) return;
		goal = goal.Within( course.Ground.Extent );
		rate = Quick;
	}

	/// <summary>The height looked at drifts with the ground, or with the level being built on.</summary>
	void Follow()
	{
		var ground = course.Ground;
		var at = goal.Focus;
		float want = at.z;
		if ( Builder.Current?.WorkHeight is float level ) want = level;
		else if ( ground.Solid( at ) )
		{
			// Averaged over the middle of the picture, so that small bumps do not rock it.
			float wide = goal.Distance * .08f, sum = 0;
			int n = 0;
			for ( int i = 0; i < 5; i++ )
			{
				var p = at + (i == 0 ? Vector3.Zero : Rotation.FromYaw( i * 90 ).Forward * wide);
				if ( !ground.Solid( p ) ) continue;
				sum += ground.HeightAt( p );
				n++;
			}
			want = sum / n;
		}
		goal = goal with { Focus = at.WithZ( at.z + (want - at.z) * (1 - MathF.Exp( -3 * RealTime.Delta )) ) };
	}

	/// <summary>Out of the ground and out of parts at once, and back down gently.</summary>
	void Pose()
	{
		eye = now.Eye;
		float need = OverheadLens.Clear( course, eye ).z - eye.z;
		lift = need >= lift ? need : MathF.Max( need, lift - MathF.Max( 20, lift ) * 4 * RealTime.Delta );
		look = now.Rotation;
		if ( lift < .01f ) return;
		eye.z += lift;
		// Seen from higher up the focus still stays in the middle.
		var toward = now.Focus - eye;
		if ( toward.WithZ( 0 ).Length > 1 ) look = Rotation.LookAt( toward );
	}

	void Point() => BuildView.Cursor = OverheadLens.Through( eye, look, Mouse.Position, Screen.Size );

	void Raise( int steps )
	{
		var builder = Builder.Current;
		if ( !builder.IsValid() ) return;
		var aim = builder.WorkHeight is float level ? Aiming.OnPlane( course, BuildView.Cursor.Position, BuildView.Cursor.Forward, Reach, level ) : Under();
		var at = aim.Hit ? aim.Point : goal.Focus;
		float ground = course.Ground.Solid( at ) ? course.Ground.HeightAt( at ) : course.Preset.KillZ + 100;
		// Over a gap between islands, start at the height being looked at.
		if ( builder.WorkHeight == null && !course.Ground.Solid( at ) ) builder.WorkHeight = MathF.Round( goal.Focus.z / WorkLevel.Step ) * WorkLevel.Step;
		builder.WorkHeight = WorkLevel.Move( builder.WorkHeight, ground, steps, course.Preset.Ceiling - 25 );
	}

	void ICameraModifier.ModifyCamera( CameraComponent camera, ref CameraView view )
	{
		if ( blend <= 0 || camera != lens || Session.Current?.Course != course ) return;
		float t = blend * blend * (3 - 2 * blend);
		view.Position = Vector3.Lerp( view.Position, eye, t );
		view.Rotation = Rotation.Slerp( view.Rotation, look, t );
		// The rider's view may be measured across the screen. Ours is always measured upwards.
		float from = camera.FovAxis == CameraComponent.Axis.Vertical ? view.FieldOfView : Screen.CreateVerticalFieldOfView( view.FieldOfView );
		view.FieldOfView = from + (OverheadLens.Fov - from) * t;
		// Nothing is ever this close from above, and a later near plane keeps thin lines steady.
		view.ZNear = MathF.Max( view.ZNear, Math.Clamp( now.Distance * .02f, 5, 60 ) * t );
		camera.FovAxis = CameraComponent.Axis.Vertical;
		camera.FieldOfView = view.FieldOfView;
		camera.WorldPosition = view.Position;
		camera.WorldRotation = view.Rotation;
		// The haze begins where the course does, so it looks the same from up here as from the ground.
		if ( fog.IsValid() ) fog.DistanceRange = fogSet = fogWas + new Vector2( 1, 1 ) * (now.Distance * t);
	}

	// ---- what only this player sees

	GameObject Props
	{
		get
		{
			if ( !props.IsValid() ) props = Kit.Child( GameObject, "Overhead", Vector3.Zero, Rotation.Identity );
			return props;
		}
	}

	/// <summary>The local suit is never drawn on foot. From above, the rider stands where they were left. While
	/// dropping in, they hang from the mouse.</summary>
	void Figure( Rider rider, Vector3? spot )
	{
		bool show = blend > .3f;
		if ( !show )
		{
			if ( figure.IsValid() ) figure.Enabled = false;
			return;
		}
		if ( !figure.IsValid() )
		{
			figure = Kit.Child( Props, "My rider", Vector3.Zero, Rotation.Identity );
			var body = Kit.Place( figure, "crew_body", Vector3.Zero, Rotation.Identity );
			Kit.Place( body, "crew_arm_l", new Vector3( 0, 10.8f, 48.5f ), Rotation.FromPitch( -4 ) );
			Kit.Place( body, "crew_arm_r", new Vector3( 0, -10.8f, 48.5f ), Rotation.FromPitch( -4 ) );
			Kit.Place( body, "hat_beacon", Vector3.Zero, Rotation.Identity );
			Kit.Place( figure, "crew_leg_l", new Vector3( 0, 5.2f, 30 ), Rotation.Identity );
			Kit.Place( figure, "crew_leg_r", new Vector3( 0, -5.2f, 30 ), Rotation.Identity );
		}
		figure.Enabled = true;
		figure.WorldPosition = spot is Vector3 at ? at : rider.WorldPosition;
		figure.WorldRotation = Rotation.FromYaw( spot != null ? now.Yaw : rider.Controller.EyeAngles.yaw );
	}

	void Plane()
	{
		var builder = Builder.Current;
		if ( !builder.IsValid() || builder.WorkHeight is not float level || !builder.Building ) { plane?.Hide(); return; }
		var pieces = builder.PreviewPieces;
		Vector3 at;
		if ( pieces.Count > 0 )
		{
			at = Vector3.Zero;
			foreach ( var p in pieces ) at += p.Position;
			at /= pieces.Count;
		}
		else
		{
			var aim = Aiming.OnPlane( course, BuildView.Cursor.Position, BuildView.Cursor.Forward, Reach, level );
			if ( !aim.Hit ) { plane?.Hide(); return; }
			at = aim.Point;
		}
		plane ??= new( Props );
		plane.Show( course, at, level, now.Distance );
	}

	// ---- hints

	void Say( bool control )
	{
		var builder = Builder.Current;
		if ( !control || !builder.IsValid() ) { Hint = shown = ""; return; }
		// The keys went down while last frame's line was on screen.
		if ( nextLesson && lessons.Notice( shown, Did ) )
		{
			nextLesson = .6f;
			try
			{
				FileSystem.Data.CreateDirectory( "overshoot" );
				FileSystem.Data.WriteJson( Learned, new Dictionary<string, int>( lessons.Done ) );
			}
			catch ( Exception e ) { Log.Warning( $"Hints not saved: {e.Message}" ); }
		}
		if ( Dropping ) { shown = ""; Hint = "Click where to land"; return; }
		shown = builder.Hint ?? "";
		if ( !builder.Building ) shown = First;
		else if ( builder.WorkHeight is float level )
		{
			// Measured from the ground below the part, which is what the eye compares it with.
			var at = builder.PreviewPieces.Count > 0 ? builder.PreviewPieces[0].Position : goal.Focus;
			float up = course.Ground.Solid( at ) ? level - course.Ground.HeightAt( at ) : level;
			shown = $"Height {up:0}" + (shown.Length > 0 ? Between + shown : "");
		}
		else if ( builder.InHand is PieceKind kind && PieceInfo.Of( kind ).Structure ) shown += (shown.Length > 0 ? Between : "") + "Ctrl + wheel  Height";
		Hint = lessons.Filter( shown );
	}

	static bool Did( string key ) => key switch
	{
		"WASD" => !Input.AnalogMove.IsNearlyZero(),
		"Wheel" => Input.MouseWheel.y != 0,
		"Middle mouse" => Input.Down( "Orbit" ) && Mouse.Delta.Length > 1,
		"Ctrl + wheel" => Input.Down( "Duck" ) && Input.MouseWheel.y != 0,
		"R" => Input.Pressed( "Rotate" ),
		"C" => Input.Pressed( "Duplicate" ),
		"X" => Input.Pressed( "Delete" ),
		"Shift" => Input.Down( "Run" ) && Input.Pressed( "Attack1" ),
		"Click" => Input.Pressed( "Attack1" ),
		"Drag" => Builder.Current?.Count > 1 && Input.Released( "Attack1" ),
		_ => false
	};
}
