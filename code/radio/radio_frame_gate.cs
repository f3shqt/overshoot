namespace Overshoot;

internal sealed class RadioFrameGate
{
	const int MaxSequence = 1000000000;
	const int ReorderWindow = 10;
	const float BurstFrames = 6, FramesPerSecond = 24;
	const double FirstFrameSeconds = 25, NextFrameSeconds = 15;
	const int FewestFramesOfPlayableTrack = 10;

	double lastFrameAt, budgetCountedAt;
	float budget = BurstFrames;
	int admitted, newest;
	uint admittedBeforeNewest;

	internal bool PlayedTooLittle => admitted < FewestFramesOfPlayableTrack;

	internal RadioFrameGate( double now ) => budgetCountedAt = now;

	internal static bool IsWellFormed( int sequence, byte[] block ) =>
		sequence is >= 1 and <= MaxSequence && RadioAudio.Valid( block );

	internal void RestartSequence( double now )
	{
		lastFrameAt = now;
		admitted = newest = 0;
		admittedBeforeNewest = 0;
	}

	internal bool HasTimedOut( double now ) => now - lastFrameAt > (admitted == 0 ? FirstFrameSeconds : NextFrameSeconds);

	internal bool TryAdmit( int sequence, double now )
	{
		int lead = sequence - newest;
		if ( lead < -ReorderWindow || lead <= 0 && (admittedBeforeNewest & AgeBit( -lead )) != 0 ) return false;
		if ( !TrySpendBudget( now ) ) return false;
		lastFrameAt = now;
		admitted++;
		if ( lead > 0 )
		{
			admittedBeforeNewest = AgeBit( 0 ) | (lead > ReorderWindow ? 0 : admittedBeforeNewest << lead);
			newest = sequence;
		}
		else admittedBeforeNewest |= AgeBit( -lead );
		return true;
	}

	static uint AgeBit( int age ) => 1u << age;

	bool TrySpendBudget( double now )
	{
		budget = Math.Min( BurstFrames, budget + (float)((now - budgetCountedAt) * FramesPerSecond) );
		budgetCountedAt = now;
		if ( budget < 1 ) return false;
		budget--;
		return true;
	}
}
