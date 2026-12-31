using static System.Buffers.Binary.BinaryPrimitives;

namespace Overshoot;

internal static class RadioAiff
{
	const int ContainerHeaderLength = 12, ChunkHeaderLength = 8;
	const int PlainFormatLength = 18, CompressionOffset = 18, CompressionNameLengthOffset = 22, CompressionNameOffset = 23;
	const int SoundHeaderLength = 8;
	const uint AifcVersion = 0xa2805140;
	const int ExtendedExponentBias = 16383;
	const int LowestPlayableExponent = 12, HighestPlayableExponent = 17;
	const int KeptBits = 16;

	readonly record struct Chunks( bool IsAifc, ReadOnlyMemory<byte> Format, ReadOnlyMemory<byte> Sound );

	internal static (short[] Mono, int Rate) Decode( byte[] data )
	{
		var chunks = ReadChunks( data );
		var format = chunks.Format.Span;
		var sound = chunks.Sound.Span;
		bool littleEndianSamples = chunks.IsAifc && format[CompressionOffset..].HasTag( "sowt" );
		bool compressed = chunks.IsAifc && !littleEndianSamples && !format[CompressionOffset..].HasTag( "NONE" );
		if ( compressed ) throw new MalformedAudioException();

		int channels = ReadInt16BigEndian( format );
		int frames = ReadInt32BigEndian( format[2..] );
		int bits = ReadUInt16BigEndian( format[6..] );
		int rate = ReadSampleRate( format[8..] );
		int sampleWidth = (bits + 7) / 8;
		int soundOffset = ReadInt32BigEndian( sound );
		if ( channels < 1 || frames is < 1 or > RadioLimits.FrameLimit || bits is < 1 or > 32 || soundOffset < 0 ||
			(long)frames * channels * sampleWidth > sound.Length - SoundHeaderLength - soundOffset ) throw new MalformedAudioException();

		var samples = sound[(SoundHeaderLength + soundOffset)..];
		return (MixToMono( samples, frames, channels, bits, sampleWidth, littleEndianSamples ), rate);
	}

	static Chunks ReadChunks( byte[] data )
	{
		ReadOnlySpan<byte> file = data;
		if ( file.Length < ContainerHeaderLength || !file.HasTag( "FORM" ) ||
			ReadInt32BigEndian( file[4..] ) != file.Length - ChunkHeaderLength ) throw new MalformedAudioException();
		bool isAifc = file[8..].HasTag( "AIFC" );
		if ( !isAifc && !file[8..].HasTag( "AIFF" ) ) throw new MalformedAudioException();

		ReadOnlyMemory<byte> format = default, sound = default;
		bool hasVersion = false;
		for ( int position = ContainerHeaderLength; position < data.Length; )
		{
			var header = file[position..];
			if ( header.Length < ChunkHeaderLength ) throw new MalformedAudioException();
			int size = ReadInt32BigEndian( header[4..] );
			int padding = size & 1;
			if ( size < 0 || size > header.Length - ChunkHeaderLength - padding ) throw new MalformedAudioException();
			var chunk = data.AsMemory( position + ChunkHeaderLength, size );
			if ( header.HasTag( "COMM" ) )
			{
				if ( !format.IsEmpty || !IsCompleteFormat( chunk.Span, isAifc ) ) throw new MalformedAudioException();
				format = chunk;
			}
			else if ( header.HasTag( "SSND" ) )
			{
				if ( !sound.IsEmpty || size < SoundHeaderLength ) throw new MalformedAudioException();
				sound = chunk;
			}
			else if ( isAifc && header.HasTag( "FVER" ) )
			{
				if ( hasVersion || size != sizeof( uint ) || ReadUInt32BigEndian( chunk.Span ) != AifcVersion ) throw new MalformedAudioException();
				hasVersion = true;
			}
			position += ChunkHeaderLength + size + padding;
		}
		if ( format.IsEmpty || sound.IsEmpty || isAifc && !hasVersion ) throw new MalformedAudioException();
		return new( isAifc, format, sound );
	}

	static bool IsCompleteFormat( ReadOnlySpan<byte> format, bool isAifc ) => isAifc
		? format.Length >= CompressionNameOffset && format[CompressionNameLengthOffset] <= format.Length - CompressionNameOffset
		: format.Length >= PlainFormatLength;

	// The rate is an 80-bit extended float: a biased exponent, then a mantissa with an explicit leading bit.
	static int ReadSampleRate( ReadOnlySpan<byte> extendedFloat )
	{
		int exponent = ReadUInt16BigEndian( extendedFloat ) - ExtendedExponentBias;
		ulong mantissa = ReadUInt64BigEndian( extendedFloat[2..] );
		bool hasLeadingBit = mantissa >> 63 != 0;
		if ( exponent is < LowestPlayableExponent or > HighestPlayableExponent || !hasLeadingBit ) throw new MalformedAudioException();
		double rate = mantissa / (double)(1UL << (63 - exponent));
		if ( !RadioLimits.IsPlayableRate( rate ) ) throw new MalformedAudioException();
		return (int)Math.Round( rate );
	}

	static short[] MixToMono( ReadOnlySpan<byte> samples, int frames, int channels, int bits, int sampleWidth, bool littleEndian )
	{
		var mono = new short[frames];
		int highByte = littleEndian ? sampleWidth - 1 : 0;
		int lowByte = littleEndian ? sampleWidth - 2 : 1;
		int validBits = 0xffff << Math.Max( 0, KeptBits - bits );
		int position = 0;
		for ( int frame = 0; frame < frames; frame++ )
		{
			int sum = 0;
			for ( int channel = 0; channel < channels; channel++, position += sampleWidth )
			{
				int sample = samples[position + highByte] << 8;
				if ( sampleWidth > 1 ) sample |= samples[position + lowByte];
				sum += unchecked( (short)(sample & validBits) );
			}
			mono[frame] = (short)(sum / channels);
		}
		return mono;
	}
}
