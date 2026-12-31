namespace Overshoot;

public static class Pads
{
	public const float StripGain = 240, StripFloor = 560, StripCap = 1800;
	public const float LaunchFloor = 700, LaunchGain = 250, LaunchCap = 2400, LaunchLift = 330;
	public const float JumpLift = 620;
	public const float ReboundPush = 460, ReboundLift = 300;
	const float AgainstStripSpeed = 60;
	const float BodyShareOverEdge = .35f, ContactDepth = 14, ContactGap = 5;
	const float ParallelDistance = 1e-5f;

	public static bool Launches( PieceKind kind ) => kind is PieceKind.JumpPad or PieceKind.LaunchPad or PieceKind.Rebound;

	public static Vector3 Velocity( PieceKind kind, Rotation padRotation, Vector3 velocity )
	{
		var forward = padRotation.Forward;
		var outward = padRotation.Up;
		float forwardSpeed = Vector3.Dot( velocity, forward ), outwardSpeed = Vector3.Dot( velocity, outward );
		Vector3 ForwardPush( float targetSpeed ) => forward * (targetSpeed - forwardSpeed);
		Vector3 OutwardPush( float targetSpeed ) => outward * (targetSpeed - outwardSpeed);
		switch ( kind )
		{
			case PieceKind.BoostStrip:
				float floor = forwardSpeed < -AgainstStripSpeed ? float.NegativeInfinity : StripFloor;
				return velocity + ForwardPush( Boosted( forwardSpeed, StripGain, floor, StripCap ) );
			case PieceKind.LaunchPad:
				return velocity + ForwardPush( Boosted( forwardSpeed, LaunchGain, LaunchFloor, LaunchCap ) )
					+ OutwardPush( MathF.Max( LaunchLift, outwardSpeed ) );
			case PieceKind.JumpPad:
				return velocity + OutwardPush( MathF.Max( JumpLift, outwardSpeed ) );
			case PieceKind.Rebound:
				var bounced = velocity + OutwardPush( MathF.Max( ReboundPush, MathF.Abs( outwardSpeed ) ) );
				return bounced.WithZ( MathF.Max( bounced.z, ReboundLift ) );
			default: return velocity;
		}
	}

	static float Boosted( float speed, float gain, float floor, float cap ) =>
		MathF.Max( speed, MathF.Min( cap, MathF.Max( floor, speed + gain ) ) );

	public static bool Contact( Piece pad, Vector3 fromCentre, Vector3 toCentre, Rotation body, Vector3 bodyHalfSize )
	{
		var padHalfSize = pad.Info.Size / 2;
		var toPadSpace = pad.Rotation.Inverse;
		float BodyExtentAlong( Vector3 axis ) => MathF.Abs( Vector3.Dot( axis, body.Forward ) ) * bodyHalfSize.x +
			MathF.Abs( Vector3.Dot( axis, body.Left ) ) * bodyHalfSize.y + MathF.Abs( Vector3.Dot( axis, body.Up ) ) * bodyHalfSize.z;
		float reachX = padHalfSize.x + BodyExtentAlong( pad.Rotation.Forward ) * BodyShareOverEdge;
		float reachY = padHalfSize.y + BodyExtentAlong( pad.Rotation.Left ) * BodyShareOverEdge;
		float restingHeight = BodyExtentAlong( pad.Rotation.Up );
		return PathCrosses( toPadSpace * (fromCentre - pad.Position), toPadSpace * (toCentre - pad.Position),
			new Vector3( -reachX, -reachY, restingHeight - ContactDepth ), new Vector3( reachX, reachY, restingHeight + ContactGap ) );
	}

	static bool PathCrosses( Vector3 from, Vector3 to, Vector3 boxLow, Vector3 boxHigh )
	{
		float enter = 0, leave = 1;
		for ( int axis = 0; axis < 3; axis++ )
		{
			float start = from[axis], travel = to[axis] - start;
			if ( MathF.Abs( travel ) < ParallelDistance )
			{
				if ( start < boxLow[axis] || start > boxHigh[axis] ) return false;
				continue;
			}
			float atLow = (boxLow[axis] - start) / travel, atHigh = (boxHigh[axis] - start) / travel;
			enter = MathF.Max( enter, MathF.Min( atLow, atHigh ) );
			leave = MathF.Min( leave, MathF.Max( atLow, atHigh ) );
			if ( enter > leave ) return false;
		}
		return true;
	}
}

public sealed class PadLatch
{
	const float RearmSeconds = .15f, LargestPadReach = 110;
	readonly Dictionary<int, float> secondsUntilArmed = new();

	public void Clear() => secondsUntilArmed.Clear();

	public bool Step( Course course, Vector3 from, Vector3 to, Rotation body, Vector3 bodyHalfSize, float stepSeconds, ref Vector3 velocity, out PieceKind fired )
	{
		fired = default;
		bool anyFired = false;
		RearmClearedPads( stepSeconds );
		foreach ( var pad in PadsAlong( course, from, to, bodyHalfSize.Length ) )
		{
			if ( !Pads.Contact( pad, from, to, body, bodyHalfSize ) ) continue;
			bool armed = !secondsUntilArmed.ContainsKey( pad.Id );
			secondsUntilArmed[pad.Id] = RearmSeconds;
			if ( !armed ) continue;
			velocity = Pads.Velocity( pad.Kind, pad.Rotation, velocity );
			if ( !anyFired || Pads.Launches( pad.Kind ) ) fired = pad.Kind;
			anyFired = true;
		}
		return anyFired;
	}

	void RearmClearedPads( float elapsedSeconds )
	{
		foreach ( int id in secondsUntilArmed.Keys.ToArray() )
			if ( (secondsUntilArmed[id] -= elapsedSeconds) <= 0 ) secondsUntilArmed.Remove( id );
	}

	static Piece[] PadsAlong( Course course, Vector3 from, Vector3 to, float bodyReach )
	{
		float reach = (to - from).Length / 2 + bodyReach + LargestPadReach;
		return course.Near( (from + to) / 2, reach ).Where( piece => piece.Info.IsPad )
			.OrderBy( pad => (pad.Position - from).LengthSquared ).ToArray();
	}
}
