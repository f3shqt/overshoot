namespace Overshoot;

/// <summary>Yaw is never wrapped, so easing always turns the way it was asked to.</summary>
public readonly record struct OverheadLens( Vector3 Focus, float Yaw, float Pitch, float Distance )
{
	public const float VerticalFieldOfView = 28;
	const float MinDistance = 300, MaxDistance = 9000, MinPitch = 15, MaxPitch = 89;
	const float DistanceScalePerNotch = .84f, OrbitDegreesPerPixel = .22f;
	const float BasePanSpeed = 200, PanSpeedPerDistance = .85f;
	const float SettledDistance = .02f, SettledDegrees = .005f;
	const float Clearance = 40;
	const int MaxLiftsOverParts = 64;

	public Rotation Rotation => Rotation.From( Pitch, Yaw, 0 );
	public Vector3 Eye => Focus - Rotation.Forward * Distance;

	public OverheadLens Pan( Vector3 forwardAndLeft, float seconds )
	{
		var direction = forwardAndLeft.WithZ( 0 );
		if ( direction.Length > 1 ) direction = direction.Normal;
		return this with { Focus = Focus + Rotation.FromYaw( Yaw ) * direction * ((BasePanSpeed + Distance * PanSpeedPerDistance) * seconds) };
	}

	public OverheadLens ZoomAbout( Vector3 fixedPoint, float notches )
	{
		float distance = Math.Clamp( Distance * MathF.Pow( DistanceScalePerNotch, notches ), MinDistance, MaxDistance );
		return this with { Focus = fixedPoint + (Focus - fixedPoint) * (distance / Distance), Distance = distance };
	}

	public OverheadLens Orbit( Vector2 dragPixels ) => this with
	{
		Yaw = Yaw - dragPixels.x * OrbitDegreesPerPixel,
		Pitch = Math.Clamp( Pitch + dragPixels.y * OrbitDegreesPerPixel, MinPitch, MaxPitch )
	};

	public OverheadLens TurnLeft( int quarters ) => this with { Yaw = Yaw + 90 * quarters };

	public OverheadLens Within( float extent ) =>
		this with { Focus = new( Math.Clamp( Focus.x, -extent, extent ), Math.Clamp( Focus.y, -extent, extent ), Focus.z ) };

	public OverheadLens Toward( OverheadLens goal, float ratePerSecond, float seconds )
	{
		float share = Easing.ShareCovered( ratePerSecond, seconds );
		var next = new OverheadLens(
			Vector3.Lerp( Focus, goal.Focus, share ),
			Easing.Mix( Yaw, goal.Yaw, share ),
			Easing.Mix( Pitch, goal.Pitch, share ),
			Easing.Mix( Distance, goal.Distance, share ) );
		return next.HasSettledOn( goal ) ? goal : next;
	}

	bool HasSettledOn( OverheadLens goal ) =>
		(Focus - goal.Focus).Length < SettledDistance && MathF.Abs( Yaw - goal.Yaw ) < SettledDegrees
		&& MathF.Abs( Pitch - goal.Pitch ) < SettledDegrees && MathF.Abs( Distance - goal.Distance ) < SettledDistance;

	public static Ray RayThroughPixel( Vector3 eye, Rotation look, Vector2 pixel, Vector2 screen )
	{
		if ( screen.x < 1 || screen.y < 1 ) return new Ray( eye, look.Forward );
		float halfHeight = MathF.Tan( VerticalFieldOfView * MathF.PI / 360 );
		float right = (pixel.x / screen.x * 2 - 1) * halfHeight * screen.x / screen.y;
		float up = (1 - pixel.y / screen.y * 2) * halfHeight;
		return new Ray( eye, (look.Forward + look.Right * right + look.Up * up).Normal );
	}

	public static IEnumerable<Vector3> CentreAndSides( Vector3 centre, float distance )
	{
		yield return centre;
		for ( int quarter = 1; quarter <= 4; quarter++ )
			yield return centre + Rotation.FromYaw( quarter * 90 ).Forward * distance;
	}

	public static Vector3 LiftOutOfCourse( Course course, Vector3 eye )
	{
		foreach ( var point in CentreAndSides( eye, Clearance ) )
			if ( course.Ground.IsSolid( point ) ) eye.z = MathF.Max( eye.z, course.Ground.HeightAt( point ) + Clearance );
		eye.z = MathF.Max( eye.z, (course.Preset.Water ?? course.Preset.KillZ) + Clearance );
		for ( int i = 0; i < MaxLiftsOverParts && TopOfPartsAround( course, eye ) is float top; i++ ) eye.z = top + Clearance;
		return eye;
	}

	static float? TopOfPartsAround( Course course, Vector3 eye )
	{
		var room = BBox.FromPositionAndSize( eye, Clearance );
		float? top = null;
		foreach ( var piece in course.Near( room ) )
			if ( Solids.Overlap( piece, room ) ) top = MathF.Max( top ?? float.MinValue, course.BoundsOf( piece.Id ).Maxs.z );
		return top;
	}
}
