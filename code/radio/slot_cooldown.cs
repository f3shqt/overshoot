namespace Overshoot;

internal sealed class SlotCooldown
{
	readonly Dictionary<int, double> endsAt = new();
	readonly double seconds;

	internal SlotCooldown( double seconds ) => this.seconds = seconds;

	internal bool TryStart( int slot )
	{
		double now = RealTime.NowDouble;
		if ( endsAt.TryGetValue( slot, out double end ) && now < end ) return false;
		endsAt[slot] = now + seconds;
		return true;
	}

	internal void Forget( int slot ) => endsAt.Remove( slot );
}
