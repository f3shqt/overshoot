namespace Overshoot;

internal sealed class RadioSpeaker
{
	const int LeadBlocks = 3, WindowBlocks = 12;
	const int FadeInSamples = 48, FadeOutSamples = 64;
	const double SilenceBeforeStoppingSeconds = .8;

	readonly Dictionary<int, byte[]> waitingBlocks = new();
	readonly short[] samples = new short[RadioAudio.Samples];
	RadioOutput output;
	int next, newest;
	bool fadeIn;
	double lastArrival;

	bool Started => next != 0;
	bool HasRunDry => output == null || output.Stream.QueuedSampleCount == 0;
	bool HasLead => waitingBlocks.Count >= LeadBlocks || newest - next >= LeadBlocks;
	bool WantsBlock => next <= newest && output.Stream.QueuedSampleCount < LeadBlocks * RadioAudio.Samples &&
		output.Stream.MaxWriteSampleCount >= RadioAudio.Samples;

	internal void Accept( int sequence, byte[] block )
	{
		if ( !RadioFrameGate.IsWellFormed( sequence, block ) || sequence < next ) return;
		if ( !Started || sequence - next >= WindowBlocks )
		{
			Stop();
			next = sequence;
		}
		newest = Math.Max( sequence, newest );
		waitingBlocks[sequence] = block;
		lastArrival = RealTime.NowDouble;
	}

	internal void Update( List<Vector3> speakers, float gain )
	{
		if ( !Started ) return;
		if ( RealTime.NowDouble - lastArrival > SilenceBeforeStoppingSeconds )
		{
			Stop();
			return;
		}
		if ( HasRunDry )
		{
			if ( !HasLead ) return;
			output ??= new RadioOutput( RadioAudio.Rate );
			fadeIn = true;
		}
		output.MatchSpeakerCount( speakers.Count );
		QueueBlocks();
		if ( !output.TryPlayAt( speakers, gain, false ) ) Stop();
	}

	void QueueBlocks()
	{
		while ( WantsBlock )
		{
			if ( waitingBlocks.Remove( next, out var block ) ) DecodeBlock( block );
			else
			{
				bool canStillArrive = next >= newest || output.Stream.QueuedSampleCount > RadioAudio.Samples;
				if ( canStillArrive ) return;
				FadeOutLastSample();
			}
			output.Write( samples.AsSpan() );
			next++;
		}
	}

	void DecodeBlock( byte[] block )
	{
		RadioAudio.Decode( block, samples );
		if ( !fadeIn ) return;
		for ( int i = 0; i < FadeInSamples; i++ ) samples[i] = (short)(samples[i] * (i / (float)FadeInSamples));
		fadeIn = false;
	}

	void FadeOutLastSample()
	{
		int last = samples[^1];
		Array.Clear( samples );
		for ( int i = 0; i < FadeOutSamples; i++ ) samples[i] = (short)(last * (FadeOutSamples - 1 - i) / FadeOutSamples);
		fadeIn = true;
	}

	internal void Stop()
	{
		output?.Stop();
		output = null;
		waitingBlocks.Clear();
		next = newest = 0;
		fadeIn = false;
	}
}
