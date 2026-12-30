namespace Overshoot;

/// <summary>Apple Lossless, mixed down to mono.</summary>
internal sealed class RadioAlac : RadioPacketReader
{
	const int SetupBytes = 24, MostFrames = 65536, MostTaps = 31;

	readonly int frameLength, depth, meanStart, meanSpeed, mostRiceBits;
	readonly int[] first, second, lowFirst, lowSecond;
	readonly long[] sum;
	readonly short[] mono;
	readonly short[][] taps = { new short[MostTaps + 1], new short[MostTaps + 1] };

	internal RadioAlac( RadioPackets packets ) : base( packets )
	{
		if ( packets.Setup.Length < SetupBytes ) throw Invalid();
		var setup = new RadioBits( packets.Setup, 0, SetupBytes );
		frameLength = setup.Get( 32 );
		int version = setup.Get( 8 );
		depth = setup.Get( 8 );
		meanSpeed = setup.Get( 8 );
		meanStart = setup.Get( 8 );
		mostRiceBits = setup.Get( 8 );
		setup.Skip( 8 + 16 + 32 + 32 );
		Rate = setup.Get( 32 );
		if ( version != 0 || frameLength is < 1 or > MostFrames || depth is not (16 or 20 or 24 or 32) || mostRiceBits is < 1 or > 30 ) throw Invalid();
		first = new int[frameLength];
		second = new int[frameLength];
		lowFirst = new int[frameLength];
		lowSecond = new int[frameLength];
		sum = new long[frameLength];
		mono = new short[frameLength];
	}

	private protected override void Decode( RadioBits bits )
	{
		int channels = 0, frames = 0;
		Array.Clear( sum );
		for ( var element = (RadioElement)bits.Get( 3 ); element != RadioElement.End; element = (RadioElement)bits.Get( 3 ) )
		{
			switch ( element )
			{
				case RadioElement.Single or RadioElement.LowEffects: frames = ReadChannels( bits, 1 ); channels++; break;
				case RadioElement.Pair: frames = ReadChannels( bits, 2 ); channels += 2; break;
				case RadioElement.Data: bits.SkipData(); break;
				case RadioElement.Fill: bits.SkipFill(); break;
				default: throw Invalid();
			}
		}
		if ( channels == 0 ) return;
		for ( int i = 0; i < frames; i++ ) mono[i] = (short)Math.Clamp( sum[i] / channels >> (depth - 16), short.MinValue, short.MaxValue );
		Write( mono.AsSpan( 0, frames ) );
	}

	int ReadChannels( RadioBits bits, int channels )
	{
		bits.Skip( 4 + 12 );
		bool partial = bits.Flag();
		int lowBits = bits.Get( 2 ) * 8;
		bool stored = bits.Flag();
		int frames = partial ? bits.Get( 32 ) : frameLength;
		if ( frames < 1 || frames > frameLength || lowBits >= depth ) throw Invalid();
		if ( stored ) ReadStored( bits, frames, channels );
		else ReadPredicted( bits, frames, channels, lowBits );
		for ( int i = 0; i < frames; i++ ) sum[i] += channels == 2 ? (long)first[i] + second[i] : first[i];
		return frames;
	}

	void ReadStored( RadioBits bits, int frames, int channels )
	{
		for ( int i = 0; i < frames; i++ )
		{
			first[i] = bits.Signed( depth );
			if ( channels == 2 ) second[i] = bits.Signed( depth );
		}
	}

	readonly record struct Prediction( int Mode, int Shift, int Speed, int Taps );

	Prediction ReadPrediction( RadioBits bits, short[] into )
	{
		var prediction = new Prediction( bits.Get( 4 ), bits.Get( 4 ), bits.Get( 3 ), bits.Get( 5 ) );
		for ( int i = 0; i < prediction.Taps; i++ ) into[i] = (short)bits.Signed( 16 );
		return prediction;
	}

	void ReadPredicted( RadioBits bits, int frames, int channels, int lowBits )
	{
		int mixShift = bits.Get( 8 ), mixWeight = bits.Signed( 8 ), width = depth - lowBits + channels - 1;
		if ( mixShift > 31 || width > 32 ) throw Invalid();
		var one = ReadPrediction( bits, taps[0] );
		var two = channels == 2 ? ReadPrediction( bits, taps[1] ) : default;
		for ( int i = 0; lowBits > 0 && i < frames; i++ )
		{
			lowFirst[i] = bits.Get( lowBits );
			if ( channels == 2 ) lowSecond[i] = bits.Get( lowBits );
		}
		ReadChannel( bits, first.AsSpan( 0, frames ), one, taps[0], width );
		if ( channels == 2 )
		{
			ReadChannel( bits, second.AsSpan( 0, frames ), two, taps[1], width );
			if ( mixWeight != 0 ) Unmix( frames, mixShift, mixWeight );
		}
		for ( int i = 0; lowBits > 0 && i < frames; i++ )
		{
			first[i] = first[i] << lowBits | lowFirst[i];
			if ( channels == 2 ) second[i] = second[i] << lowBits | lowSecond[i];
		}
	}

	void Unmix( int frames, int shift, int weight )
	{
		for ( int i = 0; i < frames; i++ )
		{
			int left = first[i] + second[i] - (int)((long)weight * second[i] >> shift);
			(first[i], second[i]) = (left, left - second[i]);
		}
	}

	void ReadChannel( RadioBits bits, Span<int> samples, Prediction prediction, short[] taps, int width )
	{
		ReadResiduals( bits, samples, meanSpeed * prediction.Speed / 4, width );
		bool summedFirst = prediction.Mode != 0;
		if ( summedFirst ) AddUp( samples, width );
		if ( prediction.Taps == MostTaps ) AddUp( samples, width );
		else if ( prediction.Taps > 0 ) Predict( samples, prediction, taps, width );
	}

	// ---- Residuals ----

	/// <summary>Rice codes whose size follows a running mean of what came before.</summary>
	void ReadResiduals( RadioBits bits, Span<int> samples, int speed, int width )
	{
		const int MeanShift = 9, QuietMean = 1 << (MeanShift - 2), MostMean = 0xffff, RunBits = 16;
		long mean = meanStart;
		int afterRun = 0;
		for ( int i = 0; i < samples.Length; )
		{
			int size = Math.Min( HighestBit( (mean >> MeanShift) + 3 ), mostRiceBits );
			long folded = ReadRice( bits, size, (1L << size) - 1, width );
			long value = folded + afterRun;
			samples[i++] = (int)((value + 1 >> 1) * ((value & 1) != 0 ? -1 : 1));
			mean = folded > MostMean ? MostMean : speed * value + mean - (speed * mean >> MeanShift);
			afterRun = 0;
			if ( mean >= QuietMean || i >= samples.Length ) continue;

			int runSize = 7 - HighestBit( mean ) + (int)(mean + 16 >> 6);
			long zeros = ReadRice( bits, runSize, (1L << runSize) - 1 & (1L << mostRiceBits) - 1, RunBits );
			if ( zeros > samples.Length - i ) throw Invalid();
			samples.Slice( i, (int)zeros ).Clear();
			i += (int)zeros;
			afterRun = zeros < MostMean ? 1 : 0;
			mean = 0;
		}
	}

	/// <summary>Minus one for zero.</summary>
	static int HighestBit( long value )
	{
		int bit = -1;
		for ( ; value > 0; value >>= 1 ) bit++;
		return bit;
	}

	static long ReadRice( RadioBits bits, int size, long multiplier, int plainWidth )
	{
		const int MostOnes = 9;
		int ones = 0;
		while ( bits.Flag() )
			if ( ++ones == MostOnes ) return bits.Read( plainWidth );
		long high = ones * multiplier;
		uint low = bits.Read( size );
		if ( low >= 2 ) return high + low - 1;
		bits.Back( 1 );
		return high;
	}

	// ---- Prediction ----

	static int Wrap( int value, int width ) => value << (32 - width) >> (32 - width);

	static void AddUp( Span<int> samples, int width )
	{
		for ( int i = 1; i < samples.Length; i++ ) samples[i] = Wrap( samples[i] + samples[i - 1], width );
	}

	/// <summary>Every sample is guessed from the ones before it, and each miss nudges the weights.</summary>
	static void Predict( Span<int> samples, Prediction prediction, short[] taps, int width )
	{
		int count = prediction.Taps, shift = prediction.Shift, half = shift > 0 ? 1 << (shift - 1) : 0;
		for ( int i = 1; i <= count && i < samples.Length; i++ ) samples[i] = Wrap( samples[i] + samples[i - 1], width );
		for ( int i = count + 1; i < samples.Length; i++ )
		{
			int oldest = samples[i - count - 1], miss = samples[i], guess = 0;
			for ( int k = 0; k < count; k++ ) guess += taps[k] * (samples[i - 1 - k] - oldest);
			samples[i] = Wrap( miss + oldest + (guess + half >> shift), width );
			int direction = Math.Sign( miss );
			for ( int k = count - 1; k >= 0 && miss * direction > 0; k-- )
			{
				int gap = oldest - samples[i - 1 - k], side = Math.Sign( gap ) * direction;
				taps[k] -= (short)side;
				miss -= (count - k) * (side * gap >> shift);
			}
		}
	}
}
