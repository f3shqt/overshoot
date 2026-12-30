namespace Overshoot;

public readonly record struct GroundStep( Vector3 Horizontal, float Friction );

public sealed class MovementState
{
	const float SlideTurnWeight = .6f;
	const float MinClimbGrade = .08f;
	const float LipReach = 44;

	Vector3 groundNormal = Vector3.Up;
	Vector3 climbNormal = Vector3.Up;
	float distanceSinceClimb = float.PositiveInfinity;
	bool sliding;
	float graceSeconds;

	public Vector3 LipNormal => distanceSinceClimb <= LipReach ? climbNormal : Vector3.Up;

	public Vector3 LaunchVelocity( Vector3 horizontal ) =>
		MovementRules.AlongSurface( MovementRules.BendOntoSurface( horizontal, groundNormal, LipNormal, 1 ), LipNormal );

	public void Land( Vector3 normal, float fallSpeed )
	{
		groundNormal = normal;
		distanceSinceClimb = float.PositiveInfinity;
		graceSeconds = MovementRules.GraceSecondsAfterFall( fallSpeed );
	}

	public void GrantLongestGrace() => graceSeconds = MovementRules.LongestGraceSeconds;

	public GroundStep AdvanceOnGround( Vector3 horizontal, Vector3 normal, Vector3 wish, bool crouching, float stepSeconds )
	{
		sliding = MovementRules.IsSliding( sliding, crouching, horizontal.Length, MovementRules.Grade( horizontal, normal ) );
		float coastShare = sliding ? 1 : MovementRules.CoastShare( horizontal.Length );
		horizontal = MovementRules.BendOntoSurface( horizontal, groundNormal, normal, coastShare );
		horizontal = MovementRules.ApplySlopeGravity( horizontal, normal, coastShare, stepSeconds );
		horizontal = MovementRules.TurnTowards( horizontal, wish, sliding ? SlideTurnWeight : coastShare, stepSeconds );
		groundNormal = normal;
		TrackClimb( horizontal, stepSeconds );
		float friction = MovementRules.Friction( horizontal, normal, wish, sliding, graceSeconds > 0 );
		graceSeconds = MathF.Max( 0, graceSeconds - stepSeconds );
		return new( horizontal, friction );
	}

	void TrackClimb( Vector3 horizontal, float stepSeconds )
	{
		if ( MovementRules.Grade( horizontal, groundNormal ) > MinClimbGrade )
		{
			climbNormal = groundNormal;
			distanceSinceClimb = 0;
		}
		else distanceSinceClimb += horizontal.Length * stepSeconds;
	}
}
