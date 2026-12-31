using static System.Buffers.Binary.BinaryPrimitives;

namespace Overshoot;

internal static class RadioWave
{
	const int ContainerHeaderLength = 12, ChunkHeaderLength = 8;
	const int MinFileLength = 44, MinContainerLength = MinFileLength - ChunkHeaderLength;
	const int PlainFormatLength = 16, ExtensibleFormatLength = 40;
	const int ExtensionOffset = 18, MinExtensionLength = 22;
	const int PcmEncoding = 1, FloatEncoding = 3, ExtensibleEncoding = 0xfffe;
	const int MaxChannels = 8;
	const int SilentByte = 128, FullScale = 32768;
	const double LoudestFloat = 16;

	readonly record struct WaveFormat( int Encoding, int Channels, int Rate, int SampleWidth )
	{
		internal int FrameWidth => Channels * SampleWidth;
	}

	internal static (short[] Mono, int Rate) Decode( byte[] data )
	{
		var (formatChunk, sampleChunk) = ReadChunks( data );
		var format = ReadFormat( formatChunk.Span );
		var samples = sampleChunk.Span;
		if ( samples.Length % format.FrameWidth != 0 || samples.Length / format.FrameWidth > RadioLimits.FrameLimit )
			throw new MalformedAudioException();
		return (MixToMono( samples, format ), format.Rate);
	}

	static (ReadOnlyMemory<byte> Format, ReadOnlyMemory<byte> Samples) ReadChunks( byte[] data )
	{
		ReadOnlySpan<byte> file = data;
		if ( file.Length < MinFileLength || !file.HasTag( "RIFF" ) || !file[8..].HasTag( "WAVE" ) ) throw new MalformedAudioException();
		int containerLength = ReadInt32LittleEndian( file[4..] );
		if ( containerLength < MinContainerLength || containerLength > file.Length - ChunkHeaderLength ) throw new MalformedAudioException();

		ReadOnlyMemory<byte> format = default, samples = default;
		int end = containerLength + ChunkHeaderLength;
		for ( int position = ContainerHeaderLength; position < end; )
		{
			if ( end - position < ChunkHeaderLength ) throw new MalformedAudioException();
			var header = file[position..];
			int size = ReadInt32LittleEndian( header[4..] );
			position += ChunkHeaderLength;
			if ( size < 0 || size > end - position ) throw new MalformedAudioException();
			if ( header.HasTag( "fmt " ) )
			{
				if ( !format.IsEmpty || !samples.IsEmpty || size < PlainFormatLength ) throw new MalformedAudioException();
				format = data.AsMemory( position, size );
			}
			else if ( header.HasTag( "data" ) )
			{
				if ( format.IsEmpty || !samples.IsEmpty || size == 0 ) throw new MalformedAudioException();
				samples = data.AsMemory( position, size );
			}
			int padding = size & 1;
			position += size + padding;
		}
		if ( format.IsEmpty || samples.IsEmpty ) throw new MalformedAudioException();
		return (format, samples);
	}

	static WaveFormat ReadFormat( ReadOnlySpan<byte> chunk )
	{
		int encoding = ReadUInt16LittleEndian( chunk ), channels = ReadUInt16LittleEndian( chunk[2..] );
		int rate = ReadInt32LittleEndian( chunk[4..] ), bytesPerSecond = ReadInt32LittleEndian( chunk[8..] );
		int frameWidth = ReadUInt16LittleEndian( chunk[12..] ), bits = ReadUInt16LittleEndian( chunk[14..] );
		if ( encoding == ExtensibleEncoding ) encoding = ReadExtensibleEncoding( chunk, bits );

		bool supportedSamples = encoding == PcmEncoding && bits is 8 or 16 or 24 or 32 || encoding == FloatEncoding && bits is 32 or 64;
		var format = new WaveFormat( encoding, channels, rate, bits / 8 );
		if ( channels is < 1 or > MaxChannels || !RadioLimits.IsPlayableRate( rate ) || !supportedSamples ||
			frameWidth != format.FrameWidth || bytesPerSecond != rate * frameWidth ) throw new MalformedAudioException();
		return format;
	}

	// Valid bits sit at the high end of each container, so 20-in-24 and 24-in-32 decode like full-width samples.
	static int ReadExtensibleEncoding( ReadOnlySpan<byte> chunk, int containerBits )
	{
		if ( chunk.Length < ExtensibleFormatLength ) throw new MalformedAudioException();
		int extensionLength = ReadUInt16LittleEndian( chunk[16..] );
		int validBits = ReadUInt16LittleEndian( chunk[18..] );
		int encoding = ReadInt32LittleEndian( chunk[24..] );
		if ( extensionLength < MinExtensionLength || extensionLength > chunk.Length - ExtensionOffset ||
			validBits == 0 || validBits > containerBits || !HasStandardSubformatSuffix( chunk ) ) throw new MalformedAudioException();
		if ( encoding == FloatEncoding && validBits != containerBits ) throw new MalformedAudioException();
		return encoding;
	}

	// Every standard subformat GUID is the encoding followed by 0000-0010-8000-00aa00389b71.
	static bool HasStandardSubformatSuffix( ReadOnlySpan<byte> chunk ) =>
		ReadUInt32BigEndian( chunk[28..] ) == 0x00001000 &&
		ReadUInt32BigEndian( chunk[32..] ) == 0x800000aa &&
		ReadUInt32BigEndian( chunk[36..] ) == 0x00389b71;

	static short[] MixToMono( ReadOnlySpan<byte> samples, WaveFormat format )
	{
		var mono = new short[samples.Length / format.FrameWidth];
		int channels = format.Channels, width = format.SampleWidth;
		bool isFloat = format.Encoding == FloatEncoding;
		int position = 0;
		for ( int frame = 0; frame < mono.Length; frame++ )
		{
			double sum = 0;
			for ( int channel = 0; channel < channels; channel++, position += width )
				sum += isFloat ? ReadFloatSample( samples[position..], width ) : ReadPcmSample( samples[position..], width );
			mono[frame] = (short)Math.Clamp( Math.Round( sum / channels ), short.MinValue, short.MaxValue );
		}
		return mono;
	}

	static double ReadFloatSample( ReadOnlySpan<byte> sample, int width )
	{
		double value = width == sizeof( float )
			? BitConverter.Int32BitsToSingle( ReadInt32LittleEndian( sample ) )
			: BitConverter.Int64BitsToDouble( ReadInt64LittleEndian( sample ) );
		if ( !double.IsFinite( value ) || Math.Abs( value ) > LoudestFloat ) throw new MalformedAudioException();
		return value * FullScale;
	}

	static int ReadPcmSample( ReadOnlySpan<byte> sample, int width ) => width == 1
		? (sample[0] - SilentByte) * 256
		: ReadInt16LittleEndian( sample[(width - sizeof( short ))..] );
}
