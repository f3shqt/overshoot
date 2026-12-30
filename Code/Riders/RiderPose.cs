namespace Overshoot;

/// <summary>What a rider is doing at one moment, already smoothed.</summary>
public struct RiderMotion
{
	/// <summary>Place in the step, in radians.</summary>
	public float Phase;
	/// <summary>From 0 to 1: steps, crouch, off the ground.</summary>
	public float Walk, Duck, Air;
	/// <summary>1 forwards, -1 backwards, 0 sideways.</summary>
	public float Travel;
	/// <summary>Degrees the player looks down.</summary>
	public float Pitch;
	/// <summary>-1 rising fast, 1 falling fast.</summary>
	public float Fall;
	/// <summary>Seconds, for wings.</summary>
	public float Clock;
}

/// <summary>Where the parts of a figure go. Arms and pack hang on the body, body and legs on the figure's floor point.</summary>
public struct RiderPose
{
	public const float SeatScale = .86f;
	public Transform Body, LeftArm, RightArm, LeftLeg, RightLeg, Pack;

	static Vector3 Mirror( Vector3 p ) => new( p.x, -p.y, p.z );

	static Transform At( Vector3 position, Rotation rotation, float height = 1 ) => new( position, rotation ) { Scale = new Vector3( 1, 1, height ) };

	/// <summary>A number patch on the left (1) or right (-1) arm.</summary>
	public static Transform PatchOn( PatchSpot spot, int side ) =>
		new( new Vector3( spot.At.x, spot.At.y * side, spot.At.z ), Rotation.FromYaw( spot.Yaw * side ) );

	public static RiderPose Stand( RiderLook look ) => Move( look, default );

	public static RiderPose Move( RiderLook look, in RiderMotion m )
	{
		float duck = m.Duck, air = m.Air;
		float stride = MathF.Sin( m.Phase ) * m.Walk * (1 - .5f * duck) * look.Stride;
		float swing = stride * (m.Travel * 26 + (1 - MathF.Abs( m.Travel )) * 11);
		// Rising leans back a little, falling reaches forward for the landing.
		float fall = m.Fall * air;
		float lean = m.Pitch * .12f + duck * 13 + m.Walk * 3 + fall * 7;

		// The rear boot rocks onto its toe. Raise the hip just enough for that toe to clear the floor.
		float tall = look.Hip.z, bent = 1 - look.DuckLegs * duck;
		float legScale = bent * (1 - .1f * air);
		float chestScale = 1 - look.DuckBody * duck;
		var step = Rotation.FromPitch( swing );
		float hip = tall * legScale * step.Up.z + look.Toe * MathF.Abs( step.Forward.z );
		hip += (tall * bent - hip) * air;

		var pose = new RiderPose();
		// In the air one knee leads and the other trails.
		pose.LeftLeg = At( look.Hip.WithZ( hip ), Rotation.FromPitch( swing - (24 + fall * 8) * air ), legScale );
		pose.RightLeg = At( Mirror( look.Hip ).WithZ( hip ), Rotation.FromPitch( -swing + (20 - fall * 12) * air ), legScale );

		// Rotate the floor-origin torso about the hips. Arms and head follow the same shoulder line.
		var chest = Rotation.FromPitch( lean );
		pose.Body = At( Vector3.Up * hip - chest.Up * (tall * chestScale), chest, chestScale );

		float left = -4 - duck * 18 - swing * .72f, right = -4 - duck * 18 + swing * .72f;
		left += (-38 - fall * 24 - left) * air;
		right += (-26 - fall * 24 - right) * air;
		float splay = look.Splay + (look.AirSplay - look.Splay + look.Flap * MathF.Sin( m.Clock * 21 )) * air;
		pose.LeftArm = At( look.Shoulder, Rotation.FromRoll( -splay ) * Rotation.FromPitch( left - lean ) );
		pose.RightArm = At( Mirror( look.Shoulder ), Rotation.FromRoll( splay ) * Rotation.FromPitch( right - lean ) );
		pose.Pack = At( Vector3.Zero, Rotation.Identity );
		return pose;
	}

	/// <summary>In a buggy. The driver holds the wheel, the passenger holds the rail.</summary>
	public static RiderPose Sit( RiderLook look, bool driver )
	{
		var legs = Rotation.FromPitch( -68 );
		var reach = Rotation.FromPitch( driver ? look.WheelReach : -30 );
		float turn = driver ? look.WheelTurn : -look.Splay, arm = driver ? look.WheelArm : 1;
		return new RiderPose
		{
			Body = At( Vector3.Zero, Rotation.Identity ),
			LeftLeg = At( look.Hip, legs, look.SeatLeg ),
			RightLeg = At( Mirror( look.Hip ), legs, look.SeatLeg ),
			LeftArm = At( look.Shoulder, Rotation.FromYaw( -turn ) * reach, arm ),
			RightArm = At( Mirror( look.Shoulder ), Rotation.FromYaw( turn ) * reach, arm ),
			Pack = At( look.SeatPack, Rotation.Identity )
		};
	}
}
