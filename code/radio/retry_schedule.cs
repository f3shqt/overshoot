namespace Overshoot;

internal sealed class RetrySchedule
{
	const int MaxAttempts = 8;

	readonly double intervalSeconds;
	int attempts;

	internal double NextAt { get; private set; }
	internal bool IsExhausted => attempts >= MaxAttempts;

	internal RetrySchedule( double intervalSeconds ) => this.intervalSeconds = intervalSeconds;

	internal bool IsWaiting( double now ) => now < NextAt;

	internal void RestartAt( double time )
	{
		ForgetAttempts();
		NextAt = time;
	}

	internal void ForgetAttempts() => attempts = 0;

	internal void CountAttempt( double now )
	{
		attempts++;
		NextAt = now + intervalSeconds;
	}
}
