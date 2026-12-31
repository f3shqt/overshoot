namespace Overshoot;

internal sealed record RadioPcm( short[] Mono, int Rate, string Error = null )
{
	const int StaticWindowsPerSecond = 12, MinStaticWindows = 4, MinStaticWindowSamples = 128;
	const long StaticLoudness = 5300;
	const int StaticCrossingPercent = 36, MaxStaticCorrelationDivisor = 4;
	const int OverlapHeadroomPeak = 26000;
	const int FadesPerSecond = 100;

	internal static RadioPcm Fail( string reason ) => new( null, 0, reason );

	internal static RadioPcm MakeSafeForSpeakers( short[] mono, int rate )
	{
		if ( !RadioLimits.IsPlayableRate( rate ) || mono == null || mono.Length == 0 ||
			mono.Length > RadioLimits.FrameLimit ) return Fail( "Invalid or oversized audio." );
		if ( HasSustainedStatic( mono, rate ) ) return Fail( "Static detected. Check the audio format." );
		LimitPeak( mono );
		FadeEdges( mono, rate );
		return new( mono, rate );
	}

	// A misread sample format plays as sustained static. Adjacent windows are required so that one drum hit passes.
	static bool HasSustainedStatic( ReadOnlySpan<short> mono, int rate )
	{
		int windowLength = rate / StaticWindowsPerSecond, staticSamples = 0;
		for ( int start = 0; start < mono.Length; start += windowLength )
		{
			var window = mono[start..Math.Min( start + windowLength, mono.Length )];
			staticSamples = IsStatic( window ) ? staticSamples + window.Length : 0;
			if ( staticSamples >= Math.Min( mono.Length, windowLength * MinStaticWindows ) ) return true;
		}
		return false;
	}

	static bool IsStatic( ReadOnlySpan<short> window )
	{
		long power = 0, neighborCorrelation = 0;
		int previous = 0, zeroCrossings = 0;
		foreach ( int sample in window )
		{
			power += sample * sample;
			neighborCorrelation += sample * previous;
			if ( (previous ^ sample) < 0 ) zeroCrossings++;
			previous = sample;
		}
		return window.Length >= MinStaticWindowSamples &&
			power > StaticLoudness * StaticLoudness * window.Length &&
			neighborCorrelation * MaxStaticCorrelationDivisor < power &&
			zeroCrossings * 100 > window.Length * StaticCrossingPercent;
	}

	static void LimitPeak( short[] mono )
	{
		int peak = 0;
		foreach ( int sample in mono ) peak = Math.Max( peak, Math.Abs( sample ) );
		if ( peak <= OverlapHeadroomPeak ) return;
		float gain = (float)OverlapHeadroomPeak / peak;
		for ( int i = 0; i < mono.Length; i++ ) mono[i] = (short)(mono[i] * gain);
	}

	static void FadeEdges( short[] mono, int rate )
	{
		int fadeLength = Math.Min( mono.Length / 2, rate / FadesPerSecond );
		for ( int i = 0; i < fadeLength; i++ )
		{
			float gain = i / (float)fadeLength;
			mono[i] = (short)(mono[i] * gain);
			mono[^(i + 1)] = (short)(mono[^(i + 1)] * gain);
		}
	}
}
