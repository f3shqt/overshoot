namespace Overshoot;

// A small reorder window smooths frame-time variation without building a
// backlog. No files are created and there is no permanent receiver cache.
internal sealed class RadioSpeaker
{
	const int Lead = 3, Window = 12;
	readonly Dictionary<int, byte[]> queued = new();
	readonly short[] buffer = new short[RadioAudio.Samples];
	RadioOutput speakers;
	SoundStream stream => speakers?.Stream;
	SoundHandle output => speakers?.Handle;
	int next, newest;
	bool fadeIn;
	double arrived;

	internal void Accept( int sequence, byte[] data )
	{
		if ( !RadioAudio.Valid( data ) || sequence < 1 || sequence > 1000000000 || sequence < next ) return;
		if ( next == 0 || sequence - next >= Window )
		{
			Stop();
			next = sequence;
		}
		newest = Math.Max( sequence, newest );
		queued[sequence] = data;
		arrived = RealTime.NowDouble;
	}

	internal void Update( List<Vector3> points, float gain )
	{
		if ( next == 0 ) return;
		if ( RealTime.NowDouble - arrived > .8 ) { Stop(); return; }
		// Refill the lead after an underrun as well as at first join. A
		// long frame should not leave the speaker permanently one block late.
		if ( stream == null || stream.QueuedSampleCount == 0 )
		{
			if ( queued.Count < Lead && newest - next < Lead ) return;
			speakers ??= new RadioOutput( RadioAudio.Rate );
			fadeIn = true;
		}
		speakers.Match( points.Count );
		while ( next <= newest && stream.QueuedSampleCount < Lead * RadioAudio.Samples &&
			stream.MaxWriteSampleCount >= RadioAudio.Samples )
		{
			if ( queued.Remove( next, out var bytes ) )
			{
				RadioAudio.Decode( bytes, buffer );
				if ( fadeIn )
				{
					// Blend a short boundary when a peer rejoins after a gap.
					for ( int i = 0; i < 48; ++i ) buffer[i] = (short)(buffer[i] * (i / 48f));
					fadeIn = false;
				}
			}
			else
			{
				if ( next >= newest || stream.QueuedSampleCount > RadioAudio.Samples ) break;
				int prior = buffer[^1];
				Array.Clear( buffer );
				for ( int i = 0; i < 64; ++i ) buffer[i] = (short)(prior * (63 - i) / 64);
				fadeIn = true;
			}
			speakers.Write( buffer.AsSpan() );
			next++;
		}
		if ( !speakers.Place( points, gain, false ) ) Stop();
	}

	internal void Stop()
	{
		speakers?.Stop();
		speakers = null;
		queued.Clear();
		next = newest = 0;
		fadeIn = false;
	}
}
