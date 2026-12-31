namespace Overshoot;

internal sealed class FlacBitReader( byte[] data )
{
	static readonly int[] LeadingZeros = CountLeadingZeros();

	// The low unreadBits bits of buffer are the unread remainder of the last byte taken from data.
	long buffer;
	int unreadBits;

	internal int BytePosition { get; private set; }
	internal bool AtEnd => BytePosition >= data.Length;

	internal static int LeadingZerosOf( byte value ) => LeadingZeros[value];

	static int[] CountLeadingZeros()
	{
		var table = new int[256];
		table[0] = 8;
		for ( int i = 1; i < table.Length; i++ ) table[i] = table[i >> 1] - 1;
		return table;
	}

	internal long ReadLong( int bitCount )
	{
		while ( unreadBits < bitCount )
		{
			buffer = (buffer << 8) | TakeByte();
			unreadBits += 8;
		}
		unreadBits -= bitCount;
		return (buffer >> unreadBits) & ((1L << bitCount) - 1);
	}

	internal int Read( int bitCount ) => (int)ReadLong( bitCount );

	internal bool ReadFlag() => Read( 1 ) != 0;

	internal long ReadSigned( int bitCount )
	{
		long sign = 1L << (bitCount - 1);
		return (ReadLong( bitCount ) ^ sign) - sign;
	}

	internal long ReadUnary( long limit )
	{
		long zeros = 0;
		int word = (int)(buffer & ((1 << unreadBits) - 1));
		if ( word == 0 )
		{
			zeros = unreadBits;
			while ( true )
			{
				if ( zeros > limit ) throw new MalformedAudioException();
				word = TakeByte();
				if ( word != 0 ) break;
				zeros += 8;
			}
			buffer = word;
			unreadBits = 8;
		}
		int bitsAfterOne = 7 - LeadingZeros[word];
		zeros += unreadBits - bitsAfterOne - 1;
		unreadBits = bitsAfterOne;
		return zeros <= limit ? zeros : throw new MalformedAudioException();
	}

	internal void SkipBytes( int count )
	{
		if ( count > data.Length - BytePosition ) throw new MalformedAudioException();
		BytePosition += count;
	}

	internal void SkipZeroPadding()
	{
		if ( Read( unreadBits ) != 0 ) throw new MalformedAudioException();
	}

	internal void VerifyChecksum( int start, RadioCrc crc, int bitCount )
	{
		uint expected = crc.Compute( data.AsSpan( start, BytePosition - start ) );
		if ( ReadLong( bitCount ) != expected ) throw new MalformedAudioException();
	}

	byte TakeByte()
	{
		if ( AtEnd ) throw new MalformedAudioException();
		return data[BytePosition++];
	}
}
