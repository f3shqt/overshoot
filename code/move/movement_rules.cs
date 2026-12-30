namespace Overshoot;

/// <summary>The velocity rules for a rider, without scene access. The stock controller keeps only horizontal
/// velocity while grounded, so <see cref="AlongSurface"/> recovers the part that follows the slope.</summary>
public static class MovementRules
{
	public const float Gravity = 800;
	public const float SprintSpeed = 320;
	public const float GripFriction = 4, StopSpeed = 100;
	public const float GroundAcceleration = 10, AirAcceleration = 100, AirSpeedCap = 30;

	const float CoastStartSpeed = SprintSpeed * 1.02f, FullCoastSpeed = 450;
	const float CoastFriction = .6f, SteepDescentFrictionShare = .35f, SteepDescentGrade = .5f;
	const float SlideFriction = .25f;
	const float SlideStartSpeed = 200, DownhillSlideStartSpeed = 60, SlideEndSpeed = 90, DownhillGrade = -.1f;
	const float MaxTurnAcceleration = 1700, MaxTurnRadiansPerSecond = 4.5f, MaxTurnBeforeBraking = MathF.PI * .55f;
	const float BrakingAlignment = -.25f;
	const float MinSteeringWish = 10;
	const float StandstillSpeed = 1;
	const float ShortestGraceSeconds = .1f, LongestGraceFallSpeed = 800;
	const float MinLaunchSpeed = 400, MinLaunchClimbSpeed = 110, MinDropBeyondLip = 6;
	const float SameSurfaceAlignment = .99999f, WallCornerCosine = .5f;
	const float MinWalkableNormalZ = .7f, NearlyVerticalNormalZ = .1f;
	const float MinSpeedWorthRestoring = 120, ExplainedSpeedShare = .975f, ExplainedSpeedLoss = 3;

	public const float LongestGraceSeconds = .25f;

	public static float CoastShare( float speed ) => Easing.SmoothStep( CoastStartSpeed, FullCoastSpeed, speed );

	public static bool IsWalkable( Vector3 normal ) => normal.z >= MinWalkableNormalZ;

	public static Vector3 AlongSurface( Vector3 horizontal, Vector3 normal )
	{
		if ( normal.z < NearlyVerticalNormalZ ) return horizontal.WithZ( 0 );
		return horizontal.WithZ( -(normal.x * horizontal.x + normal.y * horizontal.y) / normal.z );
	}

	public static float Grade( Vector3 horizontal, Vector3 normal )
	{
		float speed = horizontal.WithZ( 0 ).Length;
		return speed < StandstillSpeed ? 0 : AlongSurface( horizontal, normal ).z / speed;
	}

	public static Vector3 HorizontalAfterLanding( Vector3 impact, Vector3 normal )
	{
		float speedIntoSurface = MathF.Min( 0, Vector3.Dot( impact, normal ) );
		return (impact - normal * speedIntoSurface).WithZ( 0 );
	}

	public static float GraceSecondsAfterFall( float fallSpeed ) =>
		Easing.Mix( ShortestGraceSeconds, LongestGraceSeconds, Math.Clamp( fallSpeed / LongestGraceFallSpeed, 0, 1 ) );

	public static Vector3 BendOntoSurface( Vector3 horizontal, Vector3 previousNormal, Vector3 normal, float weight )
	{
		bool sameSurface = Vector3.Dot( previousNormal, normal ) > SameSurfaceAlignment;
		if ( weight <= 0 || sameSurface ) return horizontal;
		var previousPath = AlongSurface( horizontal, previousNormal );
		var path = previousPath - normal * Vector3.Dot( previousPath, normal );
		float speed = previousPath.Length, unblockedSpeed = path.Length;
		bool hitsWall = unblockedSpeed < speed * WallCornerCosine;
		if ( hitsWall || unblockedSpeed < StandstillSpeed ) return horizontal;
		var bent = (path * (speed / unblockedSpeed)).WithZ( 0 );
		return Vector3.Lerp( horizontal, bent, weight );
	}

	public static Vector3 ApplySlopeGravity( Vector3 horizontal, Vector3 normal, float weight, float stepSeconds ) =>
		horizontal + normal.WithZ( 0 ) * (Gravity * normal.z * weight * stepSeconds);

	public static Vector3 TurnTowards( Vector3 horizontal, Vector3 wish, float weight, float stepSeconds )
	{
		float speed = horizontal.Length;
		if ( weight <= 0 || speed < StandstillSpeed || !IsSteering( wish ) ) return horizontal;
		float heading = MathF.Atan2( horizontal.y, horizontal.x ), wishedHeading = MathF.Atan2( wish.y, wish.x );
		float turn = MathF.IEEERemainder( wishedHeading - heading, MathF.Tau );
		if ( MathF.Abs( turn ) > MaxTurnBeforeBraking ) return horizontal;
		float maxTurn = MathF.Min( MaxTurnRadiansPerSecond, MaxTurnAcceleration / speed ) * weight * stepSeconds;
		float newHeading = heading + Math.Clamp( turn, -maxTurn, maxTurn );
		return new Vector3( MathF.Cos( newHeading ), MathF.Sin( newHeading ), 0 ) * speed;
	}

	public static float Friction( Vector3 horizontal, Vector3 normal, Vector3 wish, bool sliding, bool hasGrace )
	{
		bool steering = IsSteering( wish );
		if ( IsBraking( horizontal, wish ) ) return GripFriction;
		if ( hasGrace && (steering || sliding) ) return 0;
		if ( sliding ) return SlideFriction;
		if ( !steering ) return GripFriction;
		float descentShare = Math.Clamp( -Grade( horizontal, normal ) / SteepDescentGrade, 0, 1 );
		float coastFriction = CoastFriction * Easing.Mix( 1, SteepDescentFrictionShare, descentShare );
		return Easing.Mix( GripFriction, coastFriction, CoastShare( horizontal.Length ) );
	}

	public static bool IsSliding( bool wasSliding, bool crouching, float speed, float grade )
	{
		if ( !crouching ) return false;
		bool downhill = grade < DownhillGrade;
		if ( wasSliding ) return downhill || speed > SlideEndSpeed;
		return speed > (downhill ? DownhillSlideStartSpeed : SlideStartSpeed);
	}

	public static bool IsLaunch( Vector3 velocity ) => velocity.Length >= MinLaunchSpeed && velocity.z >= MinLaunchClimbSpeed;

	public static bool GroundDropsAway( Vector3 launch, float groundOffsetAhead, float groundOffsetBeyond, float stepSeconds ) =>
		groundOffsetAhead < MathF.Max( 1, launch.z * stepSeconds * .5f ) && groundOffsetBeyond < -MinDropBeyondLip;

	public static float JumpLift( Vector3 horizontal, Vector3 normal ) =>
		MathF.Max( 0, AlongSurface( horizontal, normal ).z ) * CoastShare( horizontal.Length );

	public static bool LostSpeedUnexpectedly( Vector3 expected, Vector3 actual )
	{
		float expectedSpeed = expected.WithZ( 0 ).Length;
		return expectedSpeed > MinSpeedWorthRestoring
			&& actual.WithZ( 0 ).Length < expectedSpeed * ExplainedSpeedShare - ExplainedSpeedLoss;
	}

	public static Vector3 CapSpeedGain( Vector3 horizontal, float previousSpeed )
	{
		float speed = horizontal.Length, maxSpeed = MathF.Max( previousSpeed, SprintSpeed );
		return speed > maxSpeed ? horizontal * (maxSpeed / speed) : horizontal;
	}

	public static Vector3 PredictStockAirStep( Vector3 velocity, Vector3 wish, float stepSeconds ) =>
		Accelerate( velocity, wish, MathF.Min( wish.Length, AirSpeedCap ), AirAcceleration, stepSeconds );

	public static Vector3 PredictStockGroundStep( Vector3 velocity, Vector3 wish, float friction, float stepSeconds )
	{
		var horizontal = ApplyStockFriction( velocity.WithZ( 0 ), friction, stepSeconds );
		return Accelerate( horizontal, wish, wish.Length, GroundAcceleration, stepSeconds );
	}

	static Vector3 ApplyStockFriction( Vector3 horizontal, float friction, float stepSeconds )
	{
		float speed = horizontal.Length;
		if ( speed < .1f ) return horizontal;
		float speedLoss = MathF.Max( speed, StopSpeed ) * friction * stepSeconds;
		return horizontal * (MathF.Max( 0, speed - speedLoss ) / speed);
	}

	static Vector3 Accelerate( Vector3 velocity, Vector3 wish, float targetSpeed, float acceleration, float stepSeconds )
	{
		float wishSpeed = wish.Length;
		if ( wishSpeed <= 0 ) return velocity;
		var direction = wish / wishSpeed;
		float missingSpeed = targetSpeed - Vector3.Dot( velocity, direction );
		return missingSpeed > 0 ? velocity + direction * MathF.Min( acceleration * wishSpeed * stepSeconds, missingSpeed ) : velocity;
	}

	static bool IsSteering( Vector3 wish ) => wish.LengthSquared > MinSteeringWish * MinSteeringWish;

	static bool IsBraking( Vector3 horizontal, Vector3 wish ) =>
		IsSteering( wish ) && Vector3.Dot( horizontal, wish ) < BrakingAlignment * horizontal.Length * wish.Length;
}
