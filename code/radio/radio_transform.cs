namespace Overshoot;

/// <summary>The inverse MDCT: turns one block of frequencies into twice as many overlapping samples.</summary>
internal sealed class RadioTransform
{
	readonly int size, half;
	readonly float[] real, imaginary, output;
	readonly (float Cos, float Sin)[] twist, turns;
	readonly int[] shuffled;

	internal RadioTransform( int size )
	{
		this.size = size;
		half = size / 2;
		real = new float[half];
		imaginary = new float[half];
		output = new float[size];
		twist = Circle( half, i => (8 * i + 1) / (8.0 * size) / 2 );
		turns = Circle( half / 2, i => i / (double)half );
		shuffled = new int[half];
		for ( int i = 1; i < half; i++ ) shuffled[i] = shuffled[i >> 1] >> 1 | ((i & 1) != 0 ? half >> 1 : 0);
	}

	static (float, float)[] Circle( int count, Func<int, double> turn )
	{
		return Enumerable.Range( 0, count ).Select( i => ((float)Math.Cos( turn( i ) * Math.Tau ), (float)Math.Sin( turn( i ) * Math.Tau )) ).ToArray();
	}

	internal void Run( ReadOnlySpan<float> spectrum, Span<float> samples )
	{
		CosineTransform( spectrum );
		float scale = 1f / size;
		for ( int i = 0; i < half; i++ )
		{
			samples[i] = output[half + i] * scale;
			samples[size + half + i] = -output[i] * scale;
		}
		for ( int i = 0; i < size; i++ ) samples[half + i] = -output[size - 1 - i] * scale;
	}

	/// <summary>A DCT-IV done as a complex Fourier transform of half the size.</summary>
	void CosineTransform( ReadOnlySpan<float> spectrum )
	{
		for ( int i = 0; i < half; i++ )
		{
			float even = spectrum[2 * i], odd = spectrum[size - 1 - 2 * i];
			var (cos, sin) = twist[i];
			real[shuffled[i]] = even * cos + odd * sin;
			imaginary[shuffled[i]] = odd * cos - even * sin;
		}
		Fourier();
		for ( int i = 0; i < half; i++ )
		{
			var (cos, sin) = twist[i];
			output[2 * i] = real[i] * cos + imaginary[i] * sin;
			output[size - 1 - 2 * i] = real[i] * sin - imaginary[i] * cos;
		}
	}

	void Fourier()
	{
		for ( int reach = 1; reach < half; reach *= 2 )
		{
			int step = half / (2 * reach);
			for ( int start = 0; start < half; start += 2 * reach )
				for ( int i = 0; i < reach; i++ )
				{
					var (cos, sin) = turns[i * step];
					int a = start + i, b = a + reach;
					float re = real[b] * cos + imaginary[b] * sin, im = imaginary[b] * cos - real[b] * sin;
					real[b] = real[a] - re;
					imaginary[b] = imaginary[a] - im;
					real[a] += re;
					imaginary[a] += im;
				}
		}
	}
}
