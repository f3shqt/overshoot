namespace Overshoot;

/// <summary>The three ways a pair of AAC channels can share a band.</summary>
internal static class RadioAacStereo
{
	/// <summary>The mask says which bands hold a sum and a difference instead of left and right.</summary>
	internal static void Join( RadioAacChannel left, RadioAacChannel right, bool[] mask, bool flipsIntensity )
	{
		foreach ( var band in left.Bands() )
		{
			Span<float> a = left.Spectrum.AsSpan( band.Start, band.Width ), b = right.Spectrum.AsSpan( band.Start, band.Width );
			bool masked = mask[band.Index];
			int from = left.Books[band.Index], to = right.Books[band.Index];
			if ( RadioAacChannel.IsIntensity( to ) )
			{
				bool inverted = to == RadioAacChannel.OppositeIntensity ^ (flipsIntensity && masked);
				Copy( a, b, (inverted ? -1 : 1) * MathF.Pow( 2, -right.Scales[band.Index] / 4f ) );
			}
			else if ( !masked ) continue;
			else if ( from == RadioAacChannel.Noise && to == RadioAacChannel.Noise )
				Copy( a, b, MathF.Pow( 2, (right.Scales[band.Index] - left.Scales[band.Index]) / 4f ) );
			else if ( from < RadioAacChannel.Noise && to < RadioAacChannel.Noise ) Unmix( a, b );
		}
	}

	static void Copy( ReadOnlySpan<float> from, Span<float> to, float gain )
	{
		for ( int i = 0; i < to.Length; i++ ) to[i] = from[i] * gain;
	}

	static void Unmix( Span<float> sum, Span<float> difference )
	{
		for ( int i = 0; i < sum.Length; i++ ) (sum[i], difference[i]) = (sum[i] + difference[i], sum[i] - difference[i]);
	}
}
