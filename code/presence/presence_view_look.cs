namespace Overshoot;

public sealed partial class PresenceView
{
	const float HeadHeight = 90, NameHeight = 88;
	const float FlightRate = 9, LookPointRate = 14, PinRate = 12, MaxLookPointSlide = 3000;
	const float ClearRoomOverhead = 700, ClearRoomOnFoot = 140, ReappearShare = 1.2f;
	const float DroneFullSizeDistance = 1400, MaxDroneScale = 4;
	const float HoverHeight = 4, HoverRate = 2.1f;
	const float DroneTiltShare = .15f, MaxDroneTilt = 14;
	const float HiddenAimGap = .035f, AimGapFade = .05f;
	const float PinPixels = 30, MinPinScale = .25f, MaxPinScale = 12, PinLift = 2;
	const float MinVisiblePin = .04f, SmallestPinShare = .05f;
	const float NameAlphaOverRider = .9f;
	const float SightClearanceOverhead = 260, SightClearanceOnFoot = 90, SightAlpha = .6f, SightEndAlpha = .22f;

	GameObject pin, drone;
	Stroke sightLine;
	Vector3 droneEye, lookPoint;
	Rotation droneLook = Rotation.Identity;
	bool flying, hasLookPoint, droneTooClose;
	float pinShare;

	public Vector3 NamePosition { get; private set; }
	public float NameAlpha { get; private set; }

	void UpdateDrone( OverheadPose? camera )
	{
		if ( camera is not OverheadPose pose )
		{
			flying = false;
			if ( drone.IsValid() ) drone.Enabled = false;
			sightLine?.Hide();
			return;
		}
		Fly( pose );
		ShowDrone( pose.Pitch );
	}

	void Fly( OverheadPose pose )
	{
		var look = Rotation.From( pose.Pitch, pose.Yaw, 0 );
		if ( !flying )
		{
			flying = true;
			droneEye = Source.Rider.WorldPosition + Vector3.Up * HeadHeight;
			droneLook = look;
		}
		float share = Easing.ShareCovered( FlightRate, Time.Delta );
		droneEye = Vector3.Lerp( droneEye, pose.Eye, share );
		droneLook = Rotation.Slerp( droneLook, look, share );
	}

	void ShowDrone( float pitch )
	{
		int slot = Source.Rider.Slot;
		if ( !drone.IsValid() )
		{
			drone = Kit.Child( GameObject, "Survey drone", Vector3.Zero, Rotation.Identity );
			drone.AddComponent<ModelRenderer>().Model = SurveyDrone.DroneFor( slot );
		}
		float distance = (droneEye - MyEye).Length;
		// From above two cameras often share the same air, so it gives way before it covers the view.
		float clearRoom = BuildView.Overhead ? ClearRoomOverhead : ClearRoomOnFoot;
		droneTooClose = distance < (droneTooClose ? clearRoom * ReappearShare : clearRoom);
		drone.Enabled = !droneTooClose;
		drone.WorldScale = Vector3.One * Math.Clamp( distance / DroneFullSizeDistance, 1, MaxDroneScale );
		drone.WorldPosition = droneEye + Vector3.Up * (HoverHeight * MathF.Sin( Time.Now * HoverRate + slot ));
		float tilt = Math.Clamp( pitch * DroneTiltShare, 0, MaxDroneTilt );
		drone.WorldRotation = Rotation.From( tilt, droneLook.Angles().yaw, 0 );
	}

	void UpdatePointer( PresenceState state )
	{
		FollowLookPoint( state.LookPoint );
		bool worthShowing = state.Overhead || state.Hand != HandCode.Empty || BuildView.Overhead;
		bool pointing = hasLookPoint && presence > 0 && worthShowing;
		float targetShare = pointing ? ShareClearOfMyAim() * presence : 0;
		pinShare = Easing.Mix( pinShare, targetShare, Easing.ShareCovered( PinRate, Time.Delta ) );

		bool pinVisible = pointing && pinShare > MinVisiblePin;
		float pinScale = Math.Clamp( PixelSizeAt( lookPoint ) * PinPixels / SurveyDrone.PinHeight, MinPinScale, MaxPinScale );
		UpdatePin( pinVisible, pinScale );
		UpdateName( pinVisible, pinScale );
		UpdateSightLine( state.Overhead && pointing );
	}

	void FollowLookPoint( Vector3? target )
	{
		if ( target is Vector3 point )
		{
			bool slide = hasLookPoint && (lookPoint - point).Length < MaxLookPointSlide;
			lookPoint = slide ? Vector3.Lerp( lookPoint, point, Easing.ShareCovered( LookPointRate, Time.Delta ) ) : point;
		}
		hasLookPoint = target != null;
	}

	float ShareClearOfMyAim()
	{
		var pinOnScreen = session.Camera.PointToScreenNormal( lookPoint, out bool behindCamera );
		if ( behindCamera ) return 0;
		var screenSize = new Vector2( MathF.Max( 1, Screen.Width ), MathF.Max( 1, Screen.Height ) );
		var myAim = BuildView.Overhead ? Mouse.Position / screenSize : new Vector2( .5f, .5f );
		var gap = pinOnScreen - myAim;
		gap.x *= Screen.Aspect;
		return Math.Clamp( (gap.Length - HiddenAimGap) / AimGapFade, 0, 1 );
	}

	void UpdatePin( bool visible, float scale )
	{
		if ( !pin.IsValid() )
		{
			if ( !visible ) return;
			pin = CreatePin();
		}
		pin.Enabled = visible;
		pin.WorldScale = Vector3.One * (scale * MathF.Max( SmallestPinShare, pinShare ));
		pin.WorldPosition = lookPoint + Vector3.Up * PinLift;
		pin.WorldRotation = Rotation.FromYaw( 45 );
	}

	GameObject CreatePin()
	{
		var created = Kit.Child( GameObject, "Pin", Vector3.Zero, Rotation.Identity );
		var renderer = created.AddComponent<ModelRenderer>();
		renderer.Model = SurveyDrone.PinFor( Source.Rider.Slot );
		renderer.RenderType = ModelRenderer.ShadowRenderType.Off;
		return created;
	}

	void UpdateName( bool pinVisible, float pinScale )
	{
		if ( pinVisible )
		{
			NamePosition = lookPoint + Vector3.Up * (pinScale * SurveyDrone.PinHeight + PinLift);
			NameAlpha = pinShare;
			return;
		}
		// On foot the name tags over the riders already do this.
		NamePosition = Source.Rider.WorldPosition + Vector3.Up * NameHeight;
		NameAlpha = BuildView.Overhead ? NameAlphaOverRider : 0;
	}

	void UpdateSightLine( bool pointingFromAbove )
	{
		float clearance = BuildView.Overhead ? SightClearanceOverhead : SightClearanceOnFoot;
		bool visible = pointingFromAbove && !droneTooClose && DistanceToSegment( MyEye, droneEye, lookPoint ) > clearance;
		if ( !visible )
		{
			sightLine?.Hide();
			return;
		}
		sightLine ??= new( GameObject, "Sight line" );
		float width = StrokeWidthAt( (droneEye + lookPoint) / 2 );
		sightLine.Draw( new[] { droneEye, lookPoint }, colour.WithAlpha( SightAlpha * presence ), width, SightEndAlpha );
	}

	static float DistanceToSegment( Vector3 point, Vector3 start, Vector3 end )
	{
		var span = end - start;
		float share = span.LengthSquared < 1 ? 0 : Math.Clamp( Vector3.Dot( point - start, span ) / span.LengthSquared, 0, 1 );
		return (start + span * share - point).Length;
	}
}
