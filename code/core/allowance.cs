namespace Overshoot;

public sealed class Allowance
{
	readonly float perSecond, burst;
	float remaining;
	double? lastAskedSeconds;

	public Allowance( float perSecond, float burst )
	{
		this.perSecond = perSecond;
		this.burst = burst;
		remaining = burst;
	}

	public bool Take( double nowSeconds )
	{
		if ( lastAskedSeconds is double last ) remaining = MathF.Min( burst, remaining + (float)Math.Max( 0, nowSeconds - last ) * perSecond );
		lastAskedSeconds = nowSeconds;
		if ( remaining < 1 ) return false;
		remaining--;
		return true;
	}
}
