namespace Overshoot;

/// <summary>The only format allowed into either speaker is signed, mono PCM16.
/// Evaluate before transmitting or starting a sound, never after a loud first frame.</summary>
internal sealed record RadioPcm( short[] Mono, int Rate, string Error = null )
{
	internal static RadioPcm Fail( string reason ) => new( null, 0, reason );

	internal static RadioPcm Check( short[] mono, int rate )
	{
		if ( rate is < 8000 or > 192000 || mono == null || mono.Length == 0 ||
			mono.Length > RadioLimits.FrameLimit ) return Fail( "Invalid or oversized audio." );

		// A misread sample container produces sustained, high-energy, largely
		// uncorrelated noise. Require adjacent windows to avoid rejecting a
		// single drum transient. Never amplify quiet or silent material.
		int window = rate / 12, suspect = 0, peak = 0;
		for ( int start = 0; start < mono.Length; start += window )
		{
			int end = Math.Min( start + window, mono.Length ), n = end - start;
			long power = 0, neighbor = 0;
			int previous = 0, crossings = 0;
			for ( int i = start; i < end; i++ )
			{
				int sample = mono[i];
				peak = Math.Max( peak, Math.Abs( sample ) );
				power += sample * sample;
				neighbor += sample * previous;
				if ( (previous ^ sample) < 0 ) crossings++;
				previous = sample;
			}
			bool harsh = n >= 128 && power > 5300L * 5300 * n &&
				neighbor * 4 < power && crossings * 100 > n * 36;
			suspect = harsh ? suspect + n : 0;
			if ( suspect >= Math.Min( mono.Length, window * 4 ) )
				return Fail( "Static detected. Check the audio format." );
		}

		// Leave headroom for overlapping cabinets. Smooth the two boundaries,
		// including a skip into a track with an unusually abrupt first sample.
		int edge = Math.Min( mono.Length / 2, rate / 100 );
		float gain = peak > 26000 ? 26000f / peak : 1f;
		if ( gain < 1 )
			for ( int i = 0; i < mono.Length; ++i ) mono[i] = (short)(mono[i] * gain);
		for ( int i = 0; i < edge; ++i )
		{
			float f = i / (float)edge;
			mono[i] = (short)(mono[i] * f);
			mono[^(i + 1)] = (short)(mono[^(i + 1)] * f);
		}
		return new( mono, rate );
	}
}
