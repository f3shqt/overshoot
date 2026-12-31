namespace Overshoot;

// System.Random is not guaranteed to repeat between .NET versions, and every machine has to roll the same world.
internal sealed class Dice
{
	uint state;

	public Dice( int seed ) => state = Shape.Hash( seed, 77, 9176 ) | 1;

	public float ZeroToOne()
	{
		state ^= state << 13;
		state ^= state >> 17;
		state ^= state << 5;
		return (state & 0xFFFFFF) / 16777216f;
	}

	public float Range( float low, float high ) => low + (high - low) * ZeroToOne();
	public int Pick( int count ) => (int)(ZeroToOne() * count);
	public bool OneIn( int count ) => Pick( count ) == 0;
	public float Radians() => Range( 0, MathF.Tau );
	public float Yaw() => Range( 0, 360 );
}
