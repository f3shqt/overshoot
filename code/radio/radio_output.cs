namespace Overshoot;

// One decoded stream, several spatial voices. Adding a speaker pads its
// first queue by the remaining lead so the next samples line up with the
// original box. Repositioning or unlinking does not restart the source.
internal sealed class RadioOutput
{
	sealed class Voice
	{
		internal SoundStream Stream;
		internal SoundHandle Handle;
		internal Voice( int rate ) => Stream = new SoundStream( rate, 1 );

		internal void Stop()
		{
			if ( Handle.IsValid() ) { Handle.Stop( 0 ); Handle.Dispose(); }
			Stream.Close();
			Stream.Dispose();
		}
	}

	readonly List<Voice> voices = new();
	static readonly short[] silence = new short[8192];
	readonly int rate;
	internal SoundStream Stream => voices[0].Stream;
	internal SoundHandle Handle => voices[0].Handle;
	internal bool Closed { get; private set; }

	internal RadioOutput( int rate )
	{
		this.rate = rate;
		voices.Add( new Voice( rate ) );
	}

	internal void Match( int count )
	{
		while ( voices.Count > count && voices.Count > 1 )
		{
			voices[^1].Stop();
			voices.RemoveAt( voices.Count - 1 );
		}
		while ( !Closed && voices.Count < count )
		{
			var voice = new Voice( rate );
			int remaining = Stream.QueuedSampleCount;
			while ( remaining > 0 )
			{
				int n = Math.Min( remaining, Math.Min( silence.Length, voice.Stream.MaxWriteSampleCount ) );
				if ( n == 0 ) break;
				voice.Stream.WriteData( silence.AsSpan( 0, n ) );
				remaining -= n;
			}
			voices.Add( voice );
		}
	}

	internal void Write( Span<short> samples )
	{
		foreach ( var voice in voices ) voice.Stream.WriteData( samples );
	}

	internal bool Place( List<Vector3> points, float gain, bool paused )
	{
		for ( int i = 0; i < voices.Count; ++i )
		{
			var voice = voices[i];
			if ( !voice.Handle.IsValid() )
			{
				if ( voice.Stream.QueuedSampleCount == 0 ) continue;
				voice.Handle = voice.Stream.Play( 0 );
				if ( !voice.Handle.IsValid() ) return false;
				Radio.Spatial( voice.Handle, points[i] );
			}
			voice.Handle.Position = points[i];
			voice.Handle.Paused = paused;
			voice.Handle.Volume = gain;
		}
		return true;
	}

	internal void Finish()
	{
		if ( Closed ) return;
		foreach ( var voice in voices ) voice.Stream.Close();
		Closed = true;
	}

	internal void Stop()
	{
		foreach ( var voice in voices ) voice.Stop();
		voices.Clear();
		Closed = true;
	}
}
