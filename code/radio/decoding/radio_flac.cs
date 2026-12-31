namespace Overshoot;

// Codes, tables and limits follow RFC 9639, sections 8 and 9.
internal sealed class RadioFlac
{
	const int MinFileLength = 42, StreamInfoLength = 34, StreamDigestLength = 16;
	const int StreamInfoType = 0, ForbiddenMetadataType = 127;
	const int MinDepth = 8, MinBlockSize = 16;
	const int MetadataBlocksPerTurn = 4096, SamplesPerTurn = 384 * 1024;
	const int InitialOutputLength = 4096, OutputBits = 16;
	const int FrameSync = 0x7ffc;
	const int LeftSideLayout = 8, SideRightLayout = 9, MidSideLayout = 10;
	const int ConstantSubframe = 0, VerbatimSubframe = 1, FirstFixedSubframe = 8, LastFixedSubframe = 12, FirstLpcSubframe = 32;
	const int MaxLpcOrder = 32, ForbiddenLpcPrecision = 16;
	const long LargestFoldedResidual = 0xfffffffe;
	const int HeaderCrcBits = 8, FrameCrcBits = 16;

	static readonly int[] Rates = { 0, 88200, 176400, 192000, 8000, 16000, 22050, 24000, 32000, 44100, 48000, 96000 };
	static readonly int[] Depths = { 0, 8, 12, 0, 16, 20, 24, 32 };
	static readonly int[][] FixedCoefficients =
	{
		Array.Empty<int>(), new[] { 1 }, new[] { 2, -1 }, new[] { 3, -3, 1 }, new[] { 4, -6, 4, -1 }
	};
	static readonly RadioCrc HeaderCrc = new( HeaderCrcBits, 0x07 );
	static readonly RadioCrc FrameCrc = new( FrameCrcBits, 0x8005 );

	readonly FlacBitReader bits;
	readonly int depth, channels, minBlockSize, maxBlockSize, minFrameLength, maxFrameLength, outputLimit;
	readonly long declaredLength;
	readonly int[] lpcCoefficients = new int[MaxLpcOrder];
	readonly long[] samples, channelSum;
	short[] output = Array.Empty<short>();
	int written, framesRead, firstBlockSize;
	bool metadataFinished;
	bool? variableBlockSizes;

	bool frameInProgress;
	int frameStart, blockSize, channelLayout, nextChannel;

	internal int Rate { get; }
	internal short[] Mono { get; private set; }
	internal bool IsFinished => Mono != null;

	bool FixedBlockSize => variableBlockSizes == false;

	internal RadioFlac( byte[] data )
	{
		if ( data == null || data.Length < MinFileLength || !new ReadOnlySpan<byte>( data ).HasTag( "fLaC" ) ) throw new MalformedAudioException();
		bits = new( data );
		bits.SkipBytes( 4 );
		metadataFinished = bits.ReadFlag();
		if ( bits.Read( 7 ) != StreamInfoType || bits.Read( 24 ) != StreamInfoLength ) throw new MalformedAudioException();
		minBlockSize = bits.Read( 16 );
		maxBlockSize = bits.Read( 16 );
		minFrameLength = bits.Read( 24 );
		maxFrameLength = bits.Read( 24 );
		Rate = bits.Read( 20 );
		channels = bits.Read( 3 ) + 1;
		depth = bits.Read( 5 ) + 1;
		declaredLength = bits.ReadLong( 36 );
		if ( declaredLength > RadioLimits.FrameLimit || !RadioLimits.IsPlayableRate( Rate ) || depth < MinDepth ||
			minBlockSize < MinBlockSize || maxBlockSize < minBlockSize ||
			maxFrameLength != 0 && minFrameLength > maxFrameLength ) throw new MalformedAudioException();
		bits.SkipBytes( StreamDigestLength );
		samples = new long[maxBlockSize];
		channelSum = new long[maxBlockSize];
		outputLimit = declaredLength == 0 ? RadioLimits.FrameLimit : (int)declaredLength;
	}

	internal void DecodeSome()
	{
		if ( !SkipMetadata() ) return;
		int samplesLeft = SamplesPerTurn;
		while ( frameInProgress || !bits.AtEnd )
		{
			if ( !frameInProgress ) StartFrame();
			for ( ; nextChannel < channels; nextChannel++ )
			{
				if ( blockSize > samplesLeft ) return;
				samplesLeft -= blockSize;
				ReadSubframe( IsSideChannel( nextChannel ) ? depth + 1 : depth );
				MixChannel( nextChannel );
			}
			FinishFrame();
		}
		if ( framesRead == 0 || declaredLength != 0 && written != declaredLength ) throw new MalformedAudioException();
		if ( written != output.Length ) Array.Resize( ref output, written );
		Mono = output;
	}

	bool SkipMetadata()
	{
		for ( int block = 0; !metadataFinished; block++ )
		{
			if ( block == MetadataBlocksPerTurn ) return false;
			metadataFinished = bits.ReadFlag();
			if ( bits.Read( 7 ) is StreamInfoType or ForbiddenMetadataType ) throw new MalformedAudioException();
			bits.SkipBytes( bits.Read( 24 ) );
		}
		return true;
	}

	void StartFrame()
	{
		frameStart = bits.BytePosition;
		ReadFrameHeader();
		if ( blockSize > maxBlockSize || blockSize > outputLimit - written ) throw new MalformedAudioException();
		if ( framesRead == 0 ) firstBlockSize = blockSize;
		nextChannel = 0;
		frameInProgress = true;
	}

	void ReadFrameHeader()
	{
		if ( bits.Read( 15 ) != FrameSync ) throw new MalformedAudioException();
		bool variable = bits.ReadFlag();
		if ( variableBlockSizes is { } expected && expected != variable ) throw new MalformedAudioException();
		variableBlockSizes = variable;
		int blockSizeCode = bits.Read( 4 ), rateCode = bits.Read( 4 );
		channelLayout = bits.Read( 4 );
		int depthCode = bits.Read( 3 );
		bool reservedBit = bits.ReadFlag();
		if ( reservedBit || channelLayout > MidSideLayout || ChannelsIn( channelLayout ) != channels ||
			depthCode != 0 && Depths[depthCode] != depth ) throw new MalformedAudioException();
		CheckFrameNumber( FixedBlockSize ? framesRead : written );
		blockSize = ReadBlockSize( blockSizeCode );
		if ( ReadRate( rateCode ) != Rate ) throw new MalformedAudioException();
		bits.VerifyChecksum( frameStart, HeaderCrc, HeaderCrcBits );
	}

	static int ChannelsIn( int layout ) => layout < LeftSideLayout ? layout + 1 : 2;

	bool IsSideChannel( int channel ) => channelLayout switch
	{
		SideRightLayout => channel == 0,
		LeftSideLayout or MidSideLayout => channel == 1,
		_ => false
	};

	int ReadBlockSize( int code ) => code switch
	{
		0 => throw new MalformedAudioException(),
		1 => 192,
		<= 5 => 144 << code,
		6 => bits.Read( 8 ) + 1,
		7 => bits.Read( 16 ) + 1,
		_ => 1 << code
	};

	int ReadRate( int code ) => code switch
	{
		0 => Rate,
		12 => bits.Read( 8 ) * 1000,
		13 => bits.Read( 16 ),
		14 => bits.Read( 16 ) * 10,
		15 => throw new MalformedAudioException(),
		_ => Rates[code]
	};

	// The number is stored like UTF-8, extended to seven bytes.
	void CheckFrameNumber( int expected )
	{
		int first = bits.Read( 8 );
		if ( first < 128 )
		{
			if ( first != expected ) throw new MalformedAudioException();
			return;
		}
		int length = FlacBitReader.LeadingZerosOf( (byte)~first );
		int maxLength = FixedBlockSize ? 6 : 7;
		if ( length < 2 || length > maxLength ) throw new MalformedAudioException();
		long number = first & (127 >> length);
		for ( int i = 1; i < length; i++ )
		{
			int continuation = bits.Read( 8 );
			if ( (continuation & 192) != 128 ) throw new MalformedAudioException();
			number = (number << 6) | (uint)(continuation & 63);
		}
		int bitsInShorterForm = length == 2 ? 7 : length * 5 - 4;
		if ( number < 1L << bitsInShorterForm || number != expected ) throw new MalformedAudioException();
	}

	void FinishFrame()
	{
		bits.SkipZeroPadding();
		bits.VerifyChecksum( frameStart, FrameCrc, FrameCrcBits );
		int frameLength = bits.BytePosition - frameStart;
		if ( frameLength < minFrameLength || maxFrameLength != 0 && frameLength > maxFrameLength ) throw new MalformedAudioException();
		bool tooShort = blockSize < minBlockSize || FixedBlockSize && blockSize != firstBlockSize;
		bool tooLong = FixedBlockSize && blockSize > firstBlockSize;
		if ( !bits.AtEnd && tooShort || tooLong ) throw new MalformedAudioException();
		WriteBlock();
		framesRead++;
		frameInProgress = false;
	}

	// The output grows only with verified frames, so a header that claims a huge length reserves nothing.
	void WriteBlock()
	{
		if ( written + blockSize > output.Length )
		{
			int wanted = Math.Max( written + blockSize, Math.Max( InitialOutputLength, output.Length * 2 ) );
			Array.Resize( ref output, Math.Min( outputLimit, wanted ) );
		}
		int missingBits = Math.Max( 0, OutputBits - depth ), extraBits = Math.Max( 0, depth - OutputBits );
		for ( int i = 0; i < blockSize; i++ )
			output[written++] = (short)(((channelSum[i] << missingBits) / channels) >> extraBits);
	}

	void ReadSubframe( int sampleBits )
	{
		if ( bits.ReadFlag() ) throw new MalformedAudioException();
		int type = bits.Read( 6 );
		int wastedBits = bits.ReadFlag() ? (int)bits.ReadUnary( sampleBits - 2 ) + 1 : 0;
		sampleBits -= wastedBits;
		if ( type == ConstantSubframe ) Array.Fill( samples, bits.ReadSigned( sampleBits ), 0, blockSize );
		else if ( type == VerbatimSubframe ) ReadRawSamples( blockSize, sampleBits );
		else if ( type is >= FirstFixedSubframe and <= LastFixedSubframe ) ReadFixedSubframe( type - FirstFixedSubframe, sampleBits );
		else if ( type >= FirstLpcSubframe ) ReadLpcSubframe( type - FirstLpcSubframe + 1, sampleBits );
		else throw new MalformedAudioException();
		if ( wastedBits != 0 )
			for ( int i = 0; i < blockSize; i++ ) samples[i] <<= wastedBits;
	}

	void ReadRawSamples( int count, int sampleBits )
	{
		for ( int i = 0; i < count; i++ ) samples[i] = bits.ReadSigned( sampleBits );
	}

	void ReadFixedSubframe( int order, int sampleBits )
	{
		ReadWarmUp( order, sampleBits );
		ReadResidual( order );
		RestoreFromPrediction( FixedCoefficients[order], order, 0, sampleBits );
	}

	void ReadLpcSubframe( int order, int sampleBits )
	{
		ReadWarmUp( order, sampleBits );
		int precision = bits.Read( 4 ) + 1;
		int shift = (int)bits.ReadSigned( 5 );
		if ( precision == ForbiddenLpcPrecision || shift < 0 ) throw new MalformedAudioException();
		for ( int i = 0; i < order; i++ ) lpcCoefficients[i] = (int)bits.ReadSigned( precision );
		ReadResidual( order );
		RestoreFromPrediction( lpcCoefficients, order, shift, sampleBits );
	}

	void ReadWarmUp( int order, int sampleBits )
	{
		if ( order >= blockSize ) throw new MalformedAudioException();
		ReadRawSamples( order, sampleBits );
	}

	void ReadResidual( int order )
	{
		int method = bits.Read( 2 ), partitions = 1 << bits.Read( 4 );
		int partitionSize = blockSize / partitions;
		if ( method > 1 || partitionSize <= order || partitionSize * partitions != blockSize ) throw new MalformedAudioException();
		int parameterBits = 4 + method, unencodedMarker = (1 << parameterBits) - 1;
		int start = order;
		for ( int end = partitionSize; end <= blockSize; end += partitionSize )
		{
			int riceParameter = bits.Read( parameterBits );
			if ( riceParameter == unencodedMarker ) ReadUnencodedResidual( start, end );
			else ReadRiceResidual( start, end, riceParameter );
			start = end;
		}
	}

	void ReadUnencodedResidual( int start, int end )
	{
		int residualBits = bits.Read( 5 );
		for ( int i = start; i < end; i++ ) samples[i] = residualBits == 0 ? 0 : bits.ReadSigned( residualBits );
	}

	void ReadRiceResidual( int start, int end, int riceParameter )
	{
		long maxQuotient = LargestFoldedResidual >> riceParameter;
		for ( int i = start; i < end; i++ )
		{
			long folded = (bits.ReadUnary( maxQuotient ) << riceParameter) | bits.ReadLong( riceParameter );
			if ( folded > LargestFoldedResidual ) throw new MalformedAudioException();
			samples[i] = (folded >> 1) ^ -(folded & 1);
		}
	}

	// Every restored sample is range-checked before use, which keeps later predictions from overflowing.
	void RestoreFromPrediction( int[] coefficients, int order, int shift, int sampleBits )
	{
		for ( int i = order; i < blockSize; i++ )
		{
			long prediction = 0;
			for ( int j = 0; j < order; j++ )
				prediction += samples[i - 1 - j] * coefficients[j];
			long sample = samples[i] + (prediction >> shift);
			if ( !FitsIn( sampleBits, sample ) ) throw new MalformedAudioException();
			samples[i] = sample;
		}
	}

	static bool FitsIn( int bitCount, long sample )
	{
		long bound = 1L << (bitCount - 1);
		return sample >= -bound && sample < bound;
	}

	void MixChannel( int channel )
	{
		if ( channel == 0 ) Array.Copy( samples, channelSum, blockSize );
		else if ( channelLayout < LeftSideLayout )
			for ( int i = 0; i < blockSize; i++ ) channelSum[i] += samples[i];
		else
			for ( int i = 0; i < blockSize; i++ )
			{
				var (left, right) = RestoreStereo( channelSum[i], samples[i] );
				if ( !FitsIn( depth, left ) || !FitsIn( depth, right ) ) throw new MalformedAudioException();
				channelSum[i] = left + right;
			}
	}

	(long Left, long Right) RestoreStereo( long first, long second )
	{
		if ( channelLayout == LeftSideLayout ) return (first, first - second);
		if ( channelLayout == SideRightLayout ) return (first + second, second);
		long right = first - (second >> 1);
		return (right + second, right);
	}
}
