namespace Overshoot;

/// <summary>Local, non-physical suit for one remote player. Only the rider object carries network state.</summary>
public sealed class RiderVisual : Component
{
	/// <summary>Where the suit's floor point sits in the buggy, whose origin is on the ground between the wheels.</summary>
	static readonly Vector3 DriverSeat = new( 9, 0, 0 ), PassengerSeat = new( -26, 0, 6 );
	const float SeatScale = .86f;

	public Rider Rider { get; private set; }
	GameObject body, leftArm, rightArm, leftLeg, rightLeg;
	Vector3 velocity;
	float phase, duck, air, airTime;
	bool seated;

	/// <summary>Null for the local player, whose own body stays hidden.</summary>
	public static RiderVisual Attach( Rider rider )
	{
		if ( !rider.IsValid() || !rider.IsProxy ) return null;
		// Keep our own hierarchy. Even a host viewing a client must never replicate this copy.
		var root = new GameObject( false, $"Suit {rider.Slot + 1}" ) { NetworkMode = NetworkMode.Never };
		root.WorldPosition = rider.WorldPosition;
		var suit = root.AddComponent<RiderVisual>();
		suit.Rider = rider;
		suit.Build();
		root.Enabled = true;
		return suit;
	}

	void Build()
	{
		body = Kit.Place( GameObject, "crew_body", Vector3.Zero, Rotation.Identity );
		leftArm = Kit.Place( body, "crew_arm_l", new Vector3( 0, 10.8f, 48.5f ), Rotation.Identity );
		rightArm = Kit.Place( body, "crew_arm_r", new Vector3( 0, -10.8f, 48.5f ), Rotation.Identity );
		leftLeg = Kit.Place( GameObject, "crew_leg_l", new Vector3( 0, 5.2f, 30 ), Rotation.Identity );
		rightLeg = Kit.Place( GameObject, "crew_leg_r", new Vector3( 0, -5.2f, 30 ), Rotation.Identity );
		Kit.Place( body, "hat_beacon", Vector3.Zero, Rotation.Identity );
		var patch = Badge( Rider.Slot );
		foreach ( var arm in new[] { leftArm, rightArm } )
		{
			int side = arm == leftArm ? 1 : -1;
			void Mark( Vector3 p, float yaw ) => Kit.Child( arm, "Number patch", p, Rotation.FromYaw( yaw ) )
				.AddComponent<ModelRenderer>().Model = patch;
			Mark( new Vector3( 0, side * 3.6f, -.4f ), side * 90 );
			Mark( new Vector3( 3.85f, 0, -.4f ), 0 );
			Mark( new Vector3( -3.85f, 0, -.4f ), 180 );
		}
		foreach ( var part in GameObject.GetAllObjects( false ) )
			part.NetworkMode = NetworkMode.Never;
	}

	protected override void OnUpdate()
	{
		if ( !Rider.IsValid() || !Rider.IsProxy || !Rider.Controller.IsValid() )
		{
			GameObject.Destroy();
			return;
		}
		var vehicle = Rider.Vehicle;
		if ( vehicle.IsValid() )
		{
			Sit( vehicle );
			return;
		}

		var controller = Rider.Controller;
		var eyes = controller.EyeAngles;
		var delta = Rider.WorldPosition - WorldPosition;
		WorldPosition = Rider.WorldPosition;
		WorldRotation = Rotation.FromYaw( eyes.yaw );
		if ( seated )
		{
			seated = false;
			WorldScale = Vector3.One;
			delta = velocity = Vector3.Zero;
		}
		float dt = Time.Delta;
		if ( dt <= 0 ) return;

		// Drive the steps from interpolated travel. A teleport should never count as a stride.
		float blend = 1 - MathF.Exp( -14 * dt );
		float limit = MathF.Max( 48, 4000 * dt );
		velocity = delta.Length > limit ? Vector3.Zero : velocity + (delta / dt - velocity) * blend;
		duck += ((controller.IsDucking ? 1f : 0f) - duck) * blend;
		// One missed ground contact is not a jump.
		airTime = controller.IsOnGround ? 0 : airTime + dt;
		air += ((airTime > .08f ? 1f : 0f) - air) * (1 - MathF.Exp( -10 * dt ));

		var flat = velocity.WithZ( 0 );
		float speed = MathF.Min( 245, flat.Length );
		float walk = Math.Clamp( (speed - 3) / 135f, 0, 1 ) * (1 - air);
		phase = (phase + speed * dt * .082f) % (2 * MathF.PI);
		float travel = Vector3.Dot( flat, WorldRotation.Forward ) / MathF.Max( 1, flat.Length );
		float stride = MathF.Sin( phase ) * walk * (1 - .5f * duck);
		float swing = stride * (travel * 26 + (1 - MathF.Abs( travel )) * 11);
		float pitch = Math.Clamp( eyes.pitch, -85, 85 );
		// Rising leans back a little, falling reaches forward for the landing.
		float fall = Math.Clamp( -velocity.z / 600, -1, 1 ) * air;
		float lean = pitch * .12f + duck * 13 + walk * 3 + fall * 7;

		// The rear boot rocks onto its toe. Raise the hip just enough for that toe to clear the floor.
		float legScale = (1 - .64f * duck) * (1 - .1f * air);
		float chestScale = 1 - .4f * duck;
		var step = Rotation.FromPitch( swing );
		float hip = 30 * legScale * step.Up.z + 7.97f * MathF.Abs( step.Forward.z );
		hip += (30 * (1 - .64f * duck) - hip) * air;
		// In the air one knee leads and the other trails.
		leftLeg.LocalPosition = new Vector3( 0, 5.2f, hip );
		rightLeg.LocalPosition = new Vector3( 0, -5.2f, hip );
		leftLeg.LocalRotation = Rotation.FromPitch( swing - (24 + fall * 8) * air );
		rightLeg.LocalRotation = Rotation.FromPitch( -swing + (20 - fall * 12) * air );
		leftLeg.LocalScale = rightLeg.LocalScale = new Vector3( 1, 1, legScale );

		// Rotate the floor-origin torso about the hips. Arms and helmet follow the same shoulder line.
		body.LocalRotation = Rotation.FromPitch( lean );
		body.LocalScale = new Vector3( 1, 1, chestScale );
		body.LocalPosition = Vector3.Up * hip - body.LocalRotation.Up * (30 * chestScale);

		float left = -4 - duck * 18 - swing * .72f, right = -4 - duck * 18 + swing * .72f;
		left += (-38 - fall * 24 - left) * air;
		right += (-26 - fall * 24 - right) * air;
		leftArm.LocalRotation = Rotation.FromRoll( -24 * air ) * Rotation.FromPitch( left - lean );
		rightArm.LocalRotation = Rotation.FromRoll( 24 * air ) * Rotation.FromPitch( right - lean );
	}

	void Sit( Buggy vehicle )
	{
		bool driver = vehicle.Driver == Rider.Slot;
		var frame = vehicle.WorldTransform;
		WorldPosition = frame.PointToWorld( driver ? DriverSeat : PassengerSeat );
		WorldRotation = frame.Rotation;
		if ( seated ) return;
		// The pose is fixed, so it only needs setting once for each ride.
		seated = true;
		WorldScale = Vector3.One * SeatScale;
		velocity = Vector3.Zero;
		phase = duck = air = airTime = 0;
		body.LocalScale = Vector3.One;
		body.LocalPosition = Vector3.Zero;
		body.LocalRotation = Rotation.Identity;
		leftLeg.LocalPosition = new Vector3( 0, 5.2f, 30 );
		rightLeg.LocalPosition = new Vector3( 0, -5.2f, 30 );
		leftLeg.LocalRotation = rightLeg.LocalRotation = Rotation.FromPitch( -68 );
		leftLeg.LocalScale = rightLeg.LocalScale = new Vector3( 1, 1, .7f );
		// The driver holds the wheel. The passenger holds the rail.
		float reach = driver ? -54 : -30;
		leftArm.LocalRotation = Rotation.FromPitch( reach );
		rightArm.LocalRotation = Rotation.FromPitch( reach );
	}

	// High-contrast enamel patches identify each suit from front, rear and side, even without color.
	static Model Badge( int slot )
	{
		var paint = slot switch
		{
			0 => new Color32( 255, 183, 54, 255 ),
			1 => new Color32( 61, 228, 255, 255 ),
			2 => new Color32( 171, 237, 75, 255 ),
			_ => new Color32( 255, 106, 153, 255 )
		};
		var ink = new Color32( 16, 25, 32, 255 );
		var vertices = new List<Vertex>();
		void Rect( float x, float y, float z, float w, float h, Color32 color )
		{
			Vertex V( float u, float v ) => new()
			{
				Position = new Vector3( x, y + w * u, z + h * v ), Normal = Vector3.Forward,
				Tangent = new Vector4( 0, 1, 0, 1 ), Color = color
			};
			vertices.AddRange( new[] { V( -1, -1 ), V( 1, -1 ), V( 1, 1 ), V( -1, -1 ), V( 1, 1 ), V( -1, 1 ) } );
		}
		Rect( 0, 0, 0, 2.15f, 2.65f, ink );
		Rect( .04f, 0, 0, 1.98f, 2.47f, paint );
		var digit = slot switch
		{
			0 => "010110010010111", 1 => "111001111100111",
			2 => "111001111001111", _ => "101101111001001"
		};
		for ( int i = 0; i < digit.Length; i++ )
			if ( digit[i] == '1' ) Rect( .08f, (i % 3 - 1) * .84f, (2 - i / 3) * .76f, .42f, .38f, ink );

		var mesh = new Mesh( Material.Load( "materials/default/vertex_color.vmat" ) );
		mesh.CreateVertexBuffer( vertices.Count, vertices );
		mesh.Bounds = BBox.FromPositionAndSize( Vector3.Zero, new Vector3( .2f, 4.3f, 5.3f ) );
		return Model.Builder.AddMesh( mesh ).Create();
	}
}
