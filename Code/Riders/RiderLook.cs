namespace Overshoot;

/// <summary>Where a slot number goes. On an arm, Y is counted outwards.</summary>
public readonly record struct PatchSpot( bool OnArm, Vector3 At, float Yaw );

/// <summary>One character: what it is called, where its limbs hang and how it moves. Looks only. Collision and
/// movement are the same for everyone. Inches, standing on Z 0 and facing +X.</summary>
public sealed record RiderLook
{
	/// <summary>Sent to the others. Never reuse or renumber one.</summary>
	public int Id { get; init; }
	/// <summary>Written to the player's own computer, and the name of the picture.</summary>
	public string Key { get; init; }
	public string Name { get; init; }

	/// <summary>The left limb. The right one mirrors Y.</summary>
	public Vector3 Hip { get; init; } = new( 0, 5.2f, 30 );
	public Vector3 Shoulder { get; init; } = new( 0, 10.8f, 48.5f );
	/// <summary>How far the sole reaches in front of the ankle. Lifts the hip so that a rocking foot stays above the floor.</summary>
	public float Toe { get; init; } = 7.97f;

	/// <summary>Size and speed of a step, against the crew suit.</summary>
	public float Stride { get; init; } = 1;
	public float Cadence { get; init; } = 1;
	/// <summary>Degrees the arms stand away from the body, on the ground and in the air.</summary>
	public float Splay { get; init; }
	public float AirSplay { get; init; } = 24;
	/// <summary>Degrees the arms beat up and down in the air.</summary>
	public float Flap { get; init; }
	/// <summary>How much of the legs and of the body goes away in a crouch.</summary>
	public float DuckLegs { get; init; } = .64f;
	public float DuckBody { get; init; } = .4f;

	/// <summary>Added to the floor point of a buggy seat, in the buggy's inches.</summary>
	public Vector3 Seat { get; init; }
	public float SeatLeg { get; init; } = .7f;
	/// <summary>Arm pitch, length and inward turn that put the hands on the wheel.</summary>
	public float WheelReach { get; init; } = -54;
	public float WheelArm { get; init; } = 1;
	public float WheelTurn { get; init; }
	/// <summary>Where something on the back moves to, so that it clears the roll bar.</summary>
	public Vector3 SeatPack { get; init; }

	public PatchSpot[] Patches { get; init; } = OnSleeves( 3.85f, 3.6f, -.4f );

	/// <summary>On the outside, front and back of both arms.</summary>
	public static PatchSpot[] OnSleeves( float x, float y, float z ) => new PatchSpot[]
	{
		new( true, new Vector3( 0, y, z ), 90 ), new( true, new Vector3( x, 0, z ), 0 ), new( true, new Vector3( -x, 0, z ), 180 )
	};
}

/// <summary>The characters to choose from. The first is what everyone gets when a choice is missing or unknown.</summary>
public static class Riders
{
	public static readonly RiderLook[] All =
	{
		new() { Id = 0, Key = "crew", Name = "Crew" },
		new()
		{
			Id = 1, Key = "cone", Name = "Cone", Hip = new( 0, 5.4f, 26 ), Shoulder = new( 0, 11.6f, 40 ), Toe = 8.6f,
			Cadence = 1.12f, Splay = 7, AirSplay = 30, DuckBody = .52f,
			Seat = new( 1.5f, 0, 5.6f ), SeatLeg = .8f, WheelReach = -58, WheelArm = .74f, WheelTurn = 14,
			Patches = RiderLook.OnSleeves( 3.65f, 3.65f, -9.4f )
		},
		new()
		{
			Id = 2, Key = "stork", Name = "Stork", Hip = new( 0, 4.6f, 42 ), Shoulder = new( 0, 9.6f, 57 ), Toe = 8.4f,
			Stride = .9f, Cadence = .8f, Splay = 5, AirSplay = 66, Flap = 24, DuckLegs = .74f,
			Seat = new( 0, 0, -10.3f ), SeatLeg = .5f, WheelReach = -44, WheelArm = .74f, WheelTurn = 12,
			Patches = new PatchSpot[]
			{
				new( true, new Vector3( .2f, 2.05f, -6 ), 90 ), new( false, new Vector3( 10.2f, 0, 51 ), 0 ), new( false, new Vector3( -8.2f, 0, 55.6f ), 180 )
			}
		},
		new()
		{
			Id = 3, Key = "stereo", Name = "Stereo", Hip = new( 0, 5, 27 ), Shoulder = new( 0, 10.6f, 45.5f ), Toe = 9.4f,
			Cadence = 1.1f, Splay = 3, AirSplay = 34, DuckBody = .46f,
			Seat = new( 0, 0, 2.6f ), SeatLeg = .78f, WheelReach = -52, WheelArm = .74f, WheelTurn = 13,
			Patches = RiderLook.OnSleeves( 3.55f, 3.55f, -2.6f )
		},
		new()
		{
			Id = 4, Key = "snail", Name = "Snail", Hip = new( 0, 6.6f, 17 ), Shoulder = new( 1, 13, 38 ), Toe = 8.8f,
			Stride = 1.2f, Cadence = 1.7f, Splay = 16, AirSplay = 56, DuckLegs = .5f, DuckBody = .44f,
			Seat = new( 0, 0, 11.2f ), SeatLeg = 1.1f, WheelReach = -56, WheelArm = .86f, WheelTurn = 18, SeatPack = new( 1, 0, 25 ),
			Patches = RiderLook.OnSleeves( 3.65f, 3.65f, -5.4f )
		}
	};

	/// <summary>Anything a friend's computer may send. An unknown number is the crew suit.</summary>
	public static RiderLook Find( int id ) => All.FirstOrDefault( r => r.Id == id ) ?? All[0];
	public static RiderLook Find( string key ) => All.FirstOrDefault( r => r.Key == key ) ?? All[0];
}
