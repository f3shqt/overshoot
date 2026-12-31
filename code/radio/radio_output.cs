namespace Overshoot;

internal sealed class RadioOutput
{
	const float FullVolumeDistance = 110, AudibleDistance = 1350;

	sealed class Voice
	{
		internal readonly SoundStream Stream;
		internal SoundHandle Handle;

		internal Voice( int rate ) => Stream = new SoundStream( rate, 1 );

		internal void Stop()
		{
			if ( Handle.IsValid() )
			{
				Handle.Stop( 0 );
				Handle.Dispose();
			}
			Stream.Close();
			Stream.Dispose();
		}
	}

	static readonly short[] silence = new short[8192];
	readonly List<Voice> voices = new();
	readonly int rate;

	internal SoundStream Stream => voices[0].Stream;
	internal bool Closed { get; private set; }
	internal bool IsPlaying => voices[0].Handle is var handle && handle.IsValid() && !handle.IsStopped && handle.IsPlaying;

	internal RadioOutput( int rate )
	{
		this.rate = rate;
		voices.Add( new Voice( rate ) );
	}

	internal static float CombinedLoudness( List<Vector3> speakers, Vector3 listener )
	{
		float loudness = 0;
		foreach ( var speaker in speakers )
		{
			float distance = MathF.Sqrt( (speaker - listener).LengthSquared );
			if ( distance < AudibleDistance ) loudness += FullVolumeDistance / Math.Max( FullVolumeDistance, distance );
		}
		return loudness;
	}

	internal void MatchSpeakerCount( int count )
	{
		while ( voices.Count > count && voices.Count > 1 )
		{
			voices[^1].Stop();
			voices.RemoveAt( voices.Count - 1 );
		}
		while ( !Closed && voices.Count < count )
		{
			var voice = new Voice( rate );
			QueueSilence( voice.Stream, Stream.QueuedSampleCount );
			voices.Add( voice );
		}
	}

	static void QueueSilence( SoundStream stream, int samples )
	{
		while ( samples > 0 )
		{
			int count = Math.Min( samples, Math.Min( silence.Length, stream.MaxWriteSampleCount ) );
			if ( count == 0 ) return;
			stream.WriteData( silence.AsSpan( 0, count ) );
			samples -= count;
		}
	}

	internal void Write( Span<short> samples )
	{
		foreach ( var voice in voices ) voice.Stream.WriteData( samples );
	}

	internal bool TryPlayAt( List<Vector3> speakers, float gain, bool paused )
	{
		for ( int i = 0; i < voices.Count; i++ )
		{
			var voice = voices[i];
			if ( !voice.Handle.IsValid() )
			{
				if ( voice.Stream.QueuedSampleCount == 0 ) continue;
				voice.Handle = voice.Stream.Play( 0 );
				if ( !voice.Handle.IsValid() ) return false;
				MakeSpatial( voice.Handle );
			}
			voice.Handle.Position = speakers[i];
			voice.Handle.Paused = paused;
			voice.Handle.Volume = gain;
		}
		return true;
	}

	static void MakeSpatial( SoundHandle handle )
	{
		handle.ListenLocal = false;
		handle.SpacialBlend = 1;
		handle.DistanceAttenuation = true;
		handle.FalloffMode = SoundFalloffMode.Physical;
		handle.MinDistance = FullVolumeDistance;
		handle.Distance = AudibleDistance;
		handle.DopplerScale = 0;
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
