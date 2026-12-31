namespace Overshoot;

// Encodes mono audio as IMA ADPCM. Every block carries its own first sample and step index,
// so a listener can join at any block and a lost block does not disturb the next.
internal sealed class RadioAudio
{
	const int BlocksPerSecond = 20, HeaderBytes = 3;
	const int NegativeBit = 8, StepBit = 4, HalfStepBit = 2, QuarterStepBit = 1, MagnitudeBits = 7;
	internal const int Rate = 32000, Samples = Rate / BlocksPerSecond;
	internal const double Period = (double)Samples / Rate;
	const int BlockBytes = HeaderBytes + Samples / 2;

	static readonly int[] StepIndexChanges = { -1, -1, -1, -1, 2, 4, 6, 8 };
	static readonly int[] Steps = {
		7, 8, 9, 10, 11, 12, 13, 14, 16, 17, 19, 21, 23, 25, 28, 31, 34, 37, 41, 45, 50, 55, 60,
		66, 73, 80, 88, 97, 107, 118, 130, 143, 157, 173, 190, 209, 230, 253, 279, 307, 337, 371,
		408, 449, 494, 544, 598, 658, 724, 796, 876, 963, 1060, 1166, 1282, 1411, 1552, 1707, 1878,
		2066, 2272, 2499, 2749, 3024, 3327, 3660, 4026, 4428, 4871, 5358, 5894, 6484, 7132, 7845,
		8630, 9493, 10442, 11487, 12635, 13899, 15289, 16818, 18500, 20350, 22385, 24623, 27086,
		29794, 32767
	};

	readonly short[] source;
	readonly double sourceStep;
	double cursor;
	int stepIndex;

	internal bool Ended => cursor >= source.Length;

	internal RadioAudio( short[] mono, int rate )
	{
		source = mono;
		sourceStep = rate / (double)Rate;
	}

	internal static bool Valid( byte[] block ) => block?.Length == BlockBytes && block[2] < Steps.Length;

	internal byte[] Next( bool repeat = true )
	{
		var block = new byte[BlockBytes];
		int predicted = ReadSample( repeat );
		block[0] = (byte)(predicted & 255);
		block[1] = (byte)((predicted >> 8) & 255);
		block[2] = (byte)stepIndex;
		for ( int i = 1; i < Samples; i++ )
		{
			int code = Quantize( ReadSample( repeat ) - predicted, Steps[stepIndex] );
			predicted = Predict( code, predicted, ref stepIndex );
			block[CodeByte( i )] |= (byte)(code << CodeShift( i ));
		}
		return block;
	}

	internal static void Decode( byte[] block, short[] output )
	{
		int blockStepIndex = block[2];
		int predicted = output[0] = unchecked( (short)(block[0] | block[1] << 8) );
		for ( int i = 1; i < Samples; i++ )
		{
			int code = (block[CodeByte( i )] >> CodeShift( i )) & 15;
			predicted = Predict( code, predicted, ref blockStepIndex );
			output[i] = (short)predicted;
		}
	}

	static int CodeByte( int sample ) => HeaderBytes + (sample - 1) / 2;
	static int CodeShift( int sample ) => ((sample - 1) & 1) * 4;

	static int Quantize( int difference, int step )
	{
		int code = difference < 0 ? NegativeBit : 0;
		int remaining = Math.Abs( difference );
		if ( remaining >= step ) { code |= StepBit; remaining -= step; }
		if ( remaining >= step >> 1 ) { code |= HalfStepBit; remaining -= step >> 1; }
		if ( remaining >= step >> 2 ) code |= QuarterStepBit;
		return code;
	}

	static int Predict( int code, int previous, ref int stepIndex )
	{
		int step = Steps[stepIndex];
		int difference = step >> 3;
		if ( (code & StepBit) != 0 ) difference += step;
		if ( (code & HalfStepBit) != 0 ) difference += step >> 1;
		if ( (code & QuarterStepBit) != 0 ) difference += step >> 2;
		if ( (code & NegativeBit) != 0 ) difference = -difference;
		stepIndex = Math.Clamp( stepIndex + StepIndexChanges[code & MagnitudeBits], 0, Steps.Length - 1 );
		return Math.Clamp( previous + difference, short.MinValue, short.MaxValue );
	}

	int ReadSample( bool repeat )
	{
		if ( Ended )
		{
			if ( !repeat ) return 0;
			cursor %= source.Length;
		}
		int sample = Interpolate( cursor, repeat );
		bool skipsSourceSamples = sourceStep > 1;
		if ( skipsSourceSamples ) sample = (sample + Interpolate( HalfStepAhead( repeat ), repeat )) / 2;
		cursor += sourceStep;
		if ( repeat && Ended ) cursor %= source.Length;
		return sample;
	}

	double HalfStepAhead( bool repeat )
	{
		double position = cursor + sourceStep * .5;
		if ( position < source.Length ) return position;
		return repeat ? position % source.Length : source.Length - 1;
	}

	int Interpolate( double position, bool repeat )
	{
		int index = (int)position;
		int next = index + 1;
		if ( next == source.Length ) next = repeat ? 0 : index;
		return (int)(source[index] + (source[next] - source[index]) * (position - index));
	}
}
