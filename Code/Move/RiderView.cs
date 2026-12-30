namespace Overshoot;

/// <summary>First-person camera polish for the local player: smooth crouch height and a slight widening at speed.</summary>
public sealed class RiderView : Component, ICameraModifier
{
	const float WideFrom = 380, WideFull = 1300, WideDegrees = 6, WideRate = 3.5f;

	// The native controller (order 0) sets the eye at physics-tick intervals
	// while ducking. Smooth only that vertical motion at the render rate.
	int ICameraModifier.CameraOrder => 10;

	Rider rider;
	bool ready, low;
	float previousZ, followZ, displayZ, wide;

	public static RiderView Attach( Rider rider )
	{
		var go = new GameObject( true, "Rider view" ) { NetworkMode = NetworkMode.Never };
		var view = go.AddComponent<RiderView>();
		view.rider = rider;
		return view;
	}

	/// <summary>Forget the last height, after a teleport.</summary>
	public void Snap() => ready = false;

	protected override void OnUpdate()
	{
		if ( !rider.IsValid() || rider.IsProxy ) GameObject.Destroy();
	}

	void ICameraModifier.ModifyCamera( CameraComponent camera, ref CameraView view )
	{
		if ( !rider.IsValid() || rider.IsProxy || camera != Scene.Camera ) return;
		var pc = rider.Controller;
		if ( !pc.IsValid() || !pc.UseCameraControls || pc.ThirdPerson || !pc.Body.IsValid() || rider.Vehicle.IsValid() )
		{
			ready = false;
			wide = 0;
			return;
		}
		Height( pc, camera, ref view );

		float want = Math.Clamp( (pc.Body.Velocity.WithZ( 0 ).Length - WideFrom) / (WideFull - WideFrom), 0, 1 );
		wide += (want * want * (3 - 2 * want) - wide) * (1 - MathF.Exp( -WideRate * Time.Delta ));
		if ( wide > .001f ) camera.FieldOfView = view.FieldOfView += wide * WideDegrees;
	}

	void Height( PlayerController pc, CameraComponent camera, ref CameraView view )
	{
		float target = view.Position.z;
		float dt = Time.Delta;
		float scale = MathF.Abs( pc.WorldScale.z );
		float standing = (pc.BodyHeight - pc.EyeDistanceFromTop) * scale;
		bool crouched = pc.IsOnGround && (pc.IsDucking || pc.EyePosition.z - pc.WorldPosition.z < standing - .01f);
		bool filtering = crouched || low || MathF.Abs( displayZ - previousZ ) > .01f;
		float step = target - previousZ;
		previousZ = target;
		low = crouched;
		if ( !ready || !filtering || dt <= 0 || dt > .1f || MathF.Abs( step ) > 48 * scale )
		{
			ready = true;
			displayZ = followZ = target;
			return;
		}

		// Keep actual jumps intact. Leaving the ground partway through a
		// crouch can change the controller's eye by a full stance in one tick.
		float rise = pc.IsOnGround ? 0 : Math.Clamp( pc.Body.Velocity.z * dt, MathF.Min( 0, step ), MathF.Max( 0, step ) );
		// Two short filters keep the delay near 15 ms at both 30 and 144 Hz.
		float blend = dt / (dt + .0075f);
		followZ += rise;
		displayZ += rise;
		followZ += (target - followZ) * blend;
		displayZ += (followZ - displayZ) * blend;

		// A blocked attempt to stand must never ease the camera through a roof.
		float ceiling = pc.WorldPosition.z + (pc.CurrentHeight - 4) * scale + MathF.Max( 0, pc.Headroom );
		float limit = MathF.Max( target, ceiling );
		displayZ = MathF.Min( displayZ, limit );
		followZ = MathF.Min( followZ, limit );
		if ( MathF.Abs( target - displayZ ) < .001f ) return;
		// Placement and aiming use the displayed camera.
		camera.WorldPosition = view.Position = view.Position.WithZ( displayZ );
	}
}
