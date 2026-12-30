namespace Overshoot;

/// <summary>Wheels, the driver's keys, the hint line and the camera. All of it is local.</summary>
public sealed partial class Buggy
{
	const float SteerAngle = 27, SeatScale = .86f;
	const float Closest = 120, Furthest = 460, LookIdle = 2;
	/// <summary>Kept between rides, for this player only.</summary>
	static float zoom = 215;
	static bool cockpit;
	static RealTimeUntil nextUse;

	GameObject body, pilot;
	readonly GameObject[] hubs = new GameObject[4];
	readonly float[] ride = new float[4];
	float spin, moved;
	Angles view = new( 14, 0, 0 );
	float idle, boom, height, lastYaw;
	bool framed;

	void Build()
	{
		body = Kit.Child( GameObject, "Body", Vector3.Zero, Rotation.Identity );
		body.AddComponent<ModelRenderer>().Model = BuggyArt.BodyModel;
		for ( int i = 0; i < 4; i++ )
		{
			hubs[i] = Kit.Child( GameObject, "Wheel", BuggyArt.Axle( i ), Rotation.Identity );
			hubs[i].AddComponent<ModelRenderer>().Model = BuggyArt.WheelModel;
		}
	}

	/// <summary>What E and T do right now, or empty.</summary>
	public static string Hint
	{
		get
		{
			var session = Session.Current;
			var rider = Local;
			if ( !session.IsValid() || !session.Control || BuildView.Overhead || !rider.IsValid() ) return "";
			var vehicle = rider.Vehicle;
			if ( vehicle.IsValid() ) return vehicle.Driver == rider.Slot ? "E  Leave   ·   T  Restart" : "E  Leave";
			var aimed = Aimed( rider );
			return !aimed.IsValid() || aimed.Full ? "" : aimed.Driver < 0 ? "E  Drive" : "E  Ride along";
		}
	}

	static Buggy Aimed( Rider rider ) => rider.AimObject.IsValid() ? rider.AimObject.Components.GetInAncestorsOrSelf<Buggy>() : null;

	protected override void OnUpdate()
	{
		Seats();
		Keys();
		Wheels();
		ShowPilot();
	}

	void Keys()
	{
		var session = Session.Current;
		var rider = Local;
		if ( !session.IsValid() || !session.Control || BuildView.Overhead || !rider.IsValid() || rider.IsProxy ) return;
		int seat = SeatOf( rider );
		if ( seat < 0 )
		{
			if ( !Input.Pressed( "Use" ) || !nextUse || Aimed( rider ) != this || rider.Vehicle.IsValid() ) return;
			nextUse = .25f;
			if ( Full ) session.Notify( "Both seats are taken" );
			else Request( true );
			return;
		}
		Look();
		if ( Input.Pressed( "Use" ) && nextUse )
		{
			nextUse = .25f;
			Request( false );
		}
		else if ( seat == 0 && mine && course != null && Input.Pressed( "Restart" ) ) Restart();
	}

	void Wheels()
	{
		float dt = Time.Delta;
		if ( dt <= 0 || !hubs[0].IsValid() ) return;
		var pose = WorldTransform;
		spin = (spin + Vector3.Dot( Velocity, pose.Rotation.Forward ) * dt / BuggyArt.WheelRadius * 180 / MathF.PI) % 360;
		// A parked car does not need its wheels measured every frame.
		moved = Velocity.LengthSquared > 4 || Airborne ? 1 : MathF.Max( 0, moved - dt );
		for ( int i = 0; i < 4; i++ )
		{
			var rest = BuggyArt.Axle( i );
			if ( moved > 0 )
			{
				float want = -5;
				var foot = pose.PointToWorld( rest.WithZ( 0 ) );
				if ( ((IRoad)this).Probe( foot + Vector3.Up * 16, 26, out var road ) ) want = Math.Clamp( (road.Height - foot.z) * pose.Rotation.Up.z, -5, 7 );
				ride[i] += (want - ride[i]) * (1 - MathF.Exp( -35 * dt ));
			}
			hubs[i].LocalPosition = rest + Vector3.Up * ride[i];
			hubs[i].LocalRotation = Rotation.FromYaw( i < 2 ? Wheel * SteerAngle : 0 ) * Rotation.FromPitch( spin );
		}
	}

	// ---- The local player's own suit, which nothing else draws

	void ShowPilot()
	{
		int seat = SeatOf( Local );
		if ( seat < 0 || cockpit ) { HidePilot(); return; }
		if ( pilot.IsValid() ) return;
		pilot = Kit.Child( GameObject, "Pilot", seat == 0 ? DriverSeat : PassengerSeat, Rotation.Identity );
		pilot.LocalScale = Vector3.One * SeatScale;
		Kit.Place( pilot, "crew_body", Vector3.Zero, Rotation.Identity );
		Kit.Place( pilot, "hat_beacon", Vector3.Zero, Rotation.Identity );
		var reach = Rotation.FromPitch( seat == 0 ? -54 : -30 );
		Kit.Place( pilot, "crew_arm_l", new Vector3( 0, 10.8f, 48.5f ), reach );
		Kit.Place( pilot, "crew_arm_r", new Vector3( 0, -10.8f, 48.5f ), reach );
		foreach ( int side in new[] { -1, 1 } )
			Kit.Place( pilot, side > 0 ? "crew_leg_l" : "crew_leg_r", new Vector3( 0, side * 5.2f, 30 ), Rotation.FromPitch( -68 ) ).LocalScale = new Vector3( 1, 1, .7f );
	}

	void HidePilot()
	{
		if ( pilot.IsValid() ) pilot.Destroy();
		pilot = null;
	}

	// ---- Camera

	/// <summary>Start behind the car. From here on only the mouse and a long pause move the view.</summary>
	void Board()
	{
		view = new Angles( 14, WorldRotation.Yaw(), 0 );
		framed = false;
		idle = 0;
	}

	void Look()
	{
		if ( Input.Pressed( "CameraMode" ) )
		{
			cockpit = !cockpit;
			framed = false;
		}
		zoom = Math.Clamp( zoom * MathF.Pow( .88f, Input.MouseWheel.y ), Closest, Furthest );
		var look = Input.AnalogLook;
		idle = MathF.Abs( look.pitch ) + MathF.Abs( look.yaw ) > .001f ? 0 : idle + Time.Delta;
		view.yaw += look.yaw;
		view.pitch = Math.Clamp( view.pitch + look.pitch, cockpit ? -70 : -18, cockpit ? 70 : 78 );
		view.roll = 0;
	}

	static float Between( float from, float to ) => ((to - from) % 360 + 540) % 360 - 180;

	int ICameraModifier.CameraOrder => 100;

	/// <summary>Runs after every update, so it reads the car exactly where this frame draws it.</summary>
	void ICameraModifier.ModifyCamera( CameraComponent camera, ref CameraView shot )
	{
		var rider = Local;
		int seat = SeatOf( rider );
		if ( seat < 0 || rider.IsProxy || camera != Scene.Camera || BuildView.Overhead ) { framed = false; return; }
		float dt = MathF.Min( Time.Delta, .1f );
		var car = WorldTransform;
		float yaw = car.Rotation.Yaw();
		if ( cockpit )
		{
			// The driver's eye turns with the car. The mouse looks around from there.
			if ( framed ) view.yaw += Between( lastYaw, yaw );
			lastYaw = yaw;
			framed = true;
			Show( camera, ref shot, rider, car.PointToWorld( seat == 0 ? new Vector3( 12, 0, 59 ) : new Vector3( -22, 0, 66 ) ), Rotation.From( view ) );
			return;
		}

		if ( idle > LookIdle && Vector3.Dot( Velocity, car.Rotation.Forward ) > 150 )
		{
			// Eases in, so that the view never jumps when the two seconds are up.
			float share = 1 - MathF.Exp( -1.3f * Math.Clamp( (idle - LookIdle) / 1.5f, 0, 1 ) * dt );
			view.yaw += Between( view.yaw, MathF.Atan2( Velocity.y, Velocity.x ) * 180 / MathF.PI ) * share;
			view.pitch += (14 - view.pitch) * share * .6f;
		}

		// Follow the car exactly in the plane. Only small bumps are taken out of the height. Real climbs and falls are followed.
		var pivot = car.Position + Vector3.Up * 50;
		if ( !framed ) height = pivot.z;
		height += Velocity.z * dt;
		height += (pivot.z - height) * (1 - MathF.Exp( -13 * dt ));
		pivot.z = height = Math.Clamp( height, pivot.z - 9, pivot.z + 9 );

		var way = Rotation.From( view );
		var line = Clear( Scene.Trace.Sphere( 7, pivot, pivot - way.Forward * zoom ) ).WithoutTags( "buggy" ).Run();
		float want = line.StartedSolid ? 0 : line.Hit ? MathF.Max( 0, line.Distance - 1 ) : zoom;
		// Pull in at once, ease back out.
		boom = !framed || want < boom ? want : boom + (want - boom) * (1 - MathF.Exp( -5 * dt ));
		framed = true;
		if ( pilot.IsValid() ) pilot.Enabled = boom > 40;
		Show( camera, ref shot, rider, pivot - way.Forward * boom, way );
	}

	void Show( CameraComponent camera, ref CameraView shot, Rider rider, Vector3 at, Rotation turn )
	{
		camera.WorldPosition = shot.Position = at;
		camera.WorldRotation = shot.Rotation = turn;
		// Others see where this player looks, and stepping out keeps the direction.
		if ( rider.Controller.IsValid() ) rider.Controller.EyeAngles = view;
	}
}
