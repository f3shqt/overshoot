namespace Overshoot;

// A mono, independent IMA ADPCM block every 50 ms. The initial sample and
// step index travel with each block, so joining in the middle or losing a
// packet never desynchronises the rest of the song.
internal sealed class RadioAudio
{
	internal const int Rate = 32000, Samples = Rate / 20, Bytes = 3 + Samples / 2;
	internal const double Period = (double)Samples / Rate;
	static readonly int[] Changes = { -1, -1, -1, -1, 2, 4, 6, 8 };
	static readonly int[] Steps = {
		7, 8, 9, 10, 11, 12, 13, 14, 16, 17, 19, 21, 23, 25, 28, 31, 34, 37, 41, 45, 50, 55, 60,
		66, 73, 80, 88, 97, 107, 118, 130, 143, 157, 173, 190, 209, 230, 253, 279, 307, 337, 371,
		408, 449, 494, 544, 598, 658, 724, 796, 876, 963, 1060, 1166, 1282, 1411, 1552, 1707, 1878,
		2066, 2272, 2499, 2749, 3024, 3327, 3660, 4026, 4428, 4871, 5358, 5894, 6484, 7132, 7845,
		8630, 9493, 10442, 11487, 12635, 13899, 15289, 16818, 18500, 20350, 22385, 24623, 27086,
		29794, 32767
	};

	readonly short[] samples;
	readonly double stride;
	double cursor;
	int stepIndex;
	internal bool Ended => cursor >= samples.Length;

	internal RadioAudio( short[] mono, int rate )
	{
		samples = mono;
		stride = rate / (double)Rate;
	}

	int Interpolate( double at, bool repeat )
	{
		int index = (int)at;
		int next = index + 1 == samples.Length ? repeat ? 0 : index : index + 1;
		return (int)(samples[index] + (samples[next] - samples[index]) * (at - index));
	}

	int Read( bool repeat )
	{
		if ( Ended )
		{
			if ( !repeat ) return 0;
			cursor %= samples.Length;
		}
		int result = Interpolate( cursor, repeat );
		if ( stride > 1 )
		{
			double second = cursor + stride * .5;
			if ( second >= samples.Length ) second = repeat ? second % samples.Length : samples.Length - 1;
			result = (result + Interpolate( second, repeat )) / 2;
		}
		cursor += stride;
		if ( repeat && Ended ) cursor %= samples.Length;
		return result;
	}

	static int Expand( int code, int predictor, ref int index )
	{
		int step = Steps[index];
		int delta = step >> 3;
		if ( (code & 4) != 0 ) delta += step;
		if ( (code & 2) != 0 ) delta += step >> 1;
		if ( (code & 1) != 0 ) delta += step >> 2;
		index = Math.Clamp( index + Changes[code & 7], 0, Steps.Length - 1 );
		return Math.Clamp( predictor + ((code & 8) == 0 ? delta : -delta), short.MinValue, short.MaxValue );
	}

	internal byte[] Next( bool repeat = true )
	{
		var block = new byte[Bytes];
		int previous = Read( repeat );
		block[0] = (byte)(previous & 255);
		block[1] = (byte)((previous >> 8) & 255);
		block[2] = (byte)stepIndex;
		for ( int i = 1; i < Samples; ++i )
		{
			int delta = Read( repeat ) - previous;
			int code = delta < 0 ? 8 : 0;
			delta = Math.Abs( delta );
			int step = Steps[stepIndex];
			if ( delta >= step ) { code |= 4; delta -= step; }
			if ( delta >= (step >> 1) ) { code |= 2; delta -= step >> 1; }
			if ( delta >= (step >> 2) ) code |= 1;
			previous = Expand( code, previous, ref stepIndex );
			block[3 + (i - 1) / 2] |= (byte)(code << (((i - 1) & 1) * 4));
		}
		return block;
	}

	internal static bool Valid( byte[] block ) => block?.Length == Bytes && block[2] < Steps.Length;

	internal static void Decode( byte[] block, short[] output )
	{
		int index = block[2];
		int previous = output[0] = unchecked( (short)(block[0] | block[1] << 8) );
		for ( int i = 1; i < Samples; ++i )
		{
			int code = (block[3 + (i - 1) / 2] >> (((i - 1) & 1) * 4)) & 15;
			previous = Expand( code, previous, ref index );
			output[i] = (short)previous;
		}
	}
}

