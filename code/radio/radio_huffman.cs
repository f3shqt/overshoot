namespace Overshoot;

/// <summary>A canonical code: how many codes have each length from one bit up, and the values in code order.</summary>
internal sealed class RadioHuffman( int[] counts, short[] values )
{
	internal int Read( RadioBits bits )
	{
		int code = 0, first = 0, index = 0;
		foreach ( int count in counts )
		{
			code |= bits.Get( 1 );
			if ( code - first < count ) return values[index + code - first];
			index += count;
			first = (first + count) << 1;
			code <<= 1;
		}
		throw RadioReader.Invalid();
	}
}
