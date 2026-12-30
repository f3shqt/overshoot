using System.Buffers.Binary;

namespace Overshoot;

/// <summary>Decode RIFF/WAVE in its declared container width. Passing 24-bit
/// or IEEE float bytes to a PCM16 playback path can turn a quiet file into
/// full-scale static. The speaker always gets signed, downmixed PCM16.</summary>
internal static class RadioWave
{
	static int U16( ReadOnlySpan<byte> data ) => BinaryPrimitives.ReadUInt16LittleEndian( data );
	static int I32( ReadOnlySpan<byte> data ) => BinaryPrimitives.ReadInt32LittleEndian( data );
	static uint Four( ReadOnlySpan<byte> data ) => BinaryPrimitives.ReadUInt32BigEndian( data );

	internal static short[] Decode( byte[] data, out int rate )
	{
		var bytes = data.AsSpan();
		if ( bytes.Length < 44 || Four( bytes ) != 0x52494646 || Four( bytes[8..] ) != 0x57415645 )
			throw new InvalidOperationException();

		int length = I32( bytes[4..] );
		if ( length < 36 || length > bytes.Length - 8 ) throw new InvalidOperationException();
		ReadOnlySpan<byte> fmt = default, audio = default;
		for ( int pos = 12, end = length + 8; pos < end; )
		{
			if ( end - pos < 8 ) throw new InvalidOperationException();
			uint id = Four( bytes[pos..] );
			int size = I32( bytes[(pos + 4)..] );
			pos += 8;
			if ( size < 0 || size > end - pos ) throw new InvalidOperationException();
			if ( id == 0x666d7420 ) // fmt
			{
				if ( !fmt.IsEmpty || !audio.IsEmpty || size < 16 ) throw new InvalidOperationException();
				fmt = bytes.Slice( pos, size );
			}
			if ( id == 0x64617461 ) // data
			{
				if ( fmt.IsEmpty || !audio.IsEmpty || size == 0 ) throw new InvalidOperationException();
				audio = bytes.Slice( pos, size );
			}
			pos += size + (size & 1);
		}
		if ( fmt.Length < 16 || audio.IsEmpty ) throw new InvalidOperationException();
		int type = U16( fmt ), channels = U16( fmt[2..] ), stride = U16( fmt[12..] ), bits = U16( fmt[14..] );
		rate = I32( fmt[4..] );
		if ( type == 0xfffe )
		{
			// WAVE_FORMAT_EXTENSIBLE. Valid bits are aligned to the high
			// end of each container, including 20-in-24 and 24-in-32.
			if ( fmt.Length < 40 || U16( fmt[16..] ) < 22 || U16( fmt[16..] ) > fmt.Length - 18 ||
				U16( fmt[18..] ) == 0 || U16( fmt[18..] ) > bits ||
				Four( fmt[28..] ) != 0x00001000 || Four( fmt[32..] ) != 0x800000aa ||
				Four( fmt[36..] ) != 0x00389b71 ) throw new InvalidOperationException();
			type = I32( fmt[24..] );
			if ( type == 3 && U16( fmt[18..] ) != bits ) throw new InvalidOperationException();
		}
		if ( channels is < 1 or > 8 || rate is < 8000 or > 192000 ||
			!(type == 1 && bits is 8 or 16 or 24 or 32 || type == 3 && bits is 32 or 64) ||
			stride != channels * (bits / 8) || I32( fmt[8..] ) != rate * stride ||
			audio.Length % stride != 0 || audio.Length / stride > RadioLimits.FrameLimit )
			throw new InvalidOperationException();

		var output = new short[audio.Length / stride];
		int width = bits / 8;
		for ( int i = 0; i < output.Length; i++ )
		{
			double total = 0;
			for ( int c = 0; c < channels; c++ )
			{
				if ( type == 3 )
				{
					double value = bits == 32 ? BitConverter.Int32BitsToSingle( I32( audio ) ) :
						BitConverter.Int64BitsToDouble( BinaryPrimitives.ReadInt64LittleEndian( audio ) );
					if ( !double.IsFinite( value ) || Math.Abs( value ) > 16 ) throw new InvalidOperationException();
					total += value * 32768;
				}
				else
				{
					total += width == 1 ? (audio[0] - 128) * 256 :
						BinaryPrimitives.ReadInt16LittleEndian( audio[(width - 2)..] );
				}
				audio = audio[width..];
			}
			output[i] = (short)Math.Clamp( Math.Round( total / channels ), short.MinValue, short.MaxValue );
		}
		return output;
	}
}
