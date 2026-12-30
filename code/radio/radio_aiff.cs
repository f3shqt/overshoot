using System.Buffers.Binary;

namespace Overshoot;

// The container is always big endian. Only the sample data changes order for sowt.
internal static class RadioAiff
{
	const int FrameLimit = 24 * 1024 * 1024;

	static bool Tag( ReadOnlySpan<byte> data, string name ) =>
		data[0] == name[0] && data[1] == name[1] && data[2] == name[2] && data[3] == name[3];

	static int SampleRate( ReadOnlySpan<byte> number )
	{
		// An 80-bit extended value has a biased exponent and an explicit leading bit.
		int exponent = BinaryPrimitives.ReadUInt16BigEndian( number ) - 16383;
		ulong mantissa = BinaryPrimitives.ReadUInt64BigEndian( number[2..] );
		if ( exponent is < 12 or > 17 || mantissa >> 63 == 0 ) throw new FormatException();
		double hz = mantissa / (double)(1UL << (63 - exponent));
		if ( hz is < 8000 or > 192000 ) throw new FormatException();
		return (int)Math.Round( hz );
	}

	internal static short[] Decode( byte[] data, out int rate )
	{
		ReadOnlySpan<byte> file = data;
		if ( file.Length < 12 || !Tag( file, "FORM" ) ||
			BinaryPrimitives.ReadInt32BigEndian( file[4..] ) != file.Length - 8 ) throw new FormatException();
		bool aifc = Tag( file[8..], "AIFC" );
		if ( !aifc && !Tag( file[8..], "AIFF" ) ) throw new FormatException();

		ReadOnlySpan<byte> format = default, sound = default;
		bool version = false;
		file = file[12..];
		while ( !file.IsEmpty )
		{
			if ( file.Length < 8 ) throw new FormatException();
			int size = BinaryPrimitives.ReadInt32BigEndian( file[4..] );
			if ( size < 0 || size > file.Length - 8 - (size & 1) ) throw new FormatException();
			var chunk = file.Slice( 8, size );
			if ( Tag( file, "COMM" ) )
			{
				if ( !format.IsEmpty || size < (aifc ? 23 : 18) ) throw new FormatException();
				if ( aifc && chunk[22] > size - 23 ) throw new FormatException();
				format = chunk;
			}
			else if ( Tag( file, "SSND" ) )
			{
				if ( !sound.IsEmpty || size < 8 ) throw new FormatException();
				sound = chunk;
			}
			else if ( aifc && Tag( file, "FVER" ) )
			{
				if ( version || size != 4 || BinaryPrimitives.ReadUInt32BigEndian( chunk ) != 0xa2805140u )
					throw new FormatException();
				version = true;
			}
			file = file[(8 + size + (size & 1))..];
		}
		if ( format.IsEmpty || sound.IsEmpty || aifc && !version ) throw new FormatException();
		bool little = aifc && Tag( format[18..], "sowt" );
		if ( aifc && !little && !Tag( format[18..], "NONE" ) ) throw new NotSupportedException();

		int channels = BinaryPrimitives.ReadInt16BigEndian( format );
		int frames = BinaryPrimitives.ReadInt32BigEndian( format[2..] );
		int bits = BinaryPrimitives.ReadUInt16BigEndian( format[6..] );
		rate = SampleRate( format[8..] );
		int width = (bits + 7) / 8;
		int skip = BinaryPrimitives.ReadInt32BigEndian( sound );
		if ( channels < 1 || frames is < 1 or > FrameLimit || bits is < 1 or > 32 || skip < 0 ||
			(long)frames * channels * width > sound.Length - 8 - skip ) throw new FormatException();

		// PCM is signed and left justified. Retain the high 16 bits of each
		// sample, then average the interleaved channels without changing gain.
		var mono = new short[frames];
		int index = 8 + skip + (little ? width - 1 : 0);
		int next = little ? -1 : 1;
		int mask = 0xffff << Math.Max( 0, 16 - bits );
		for ( int i = 0; i < frames; i++ )
		{
			int sum = 0;
			for ( int c = 0; c < channels; c++, index += width )
			{
				int value = sound[index] << 8;
				if ( width > 1 ) value |= sound[index + next];
				sum += unchecked( (short)(value & mask) );
			}
			mono[i] = (short)(sum / channels);
		}
		return mono;
	}
}
