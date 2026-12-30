namespace Overshoot;

/// <summary>What a packet is made of. AAC and Apple Lossless share this list.</summary>
internal enum RadioElement { Single, Pair, Coupling, LowEffects, Data, Program, Fill, End }

/// <summary>Reads numbers of any width up to 32 bits, highest bit first. Reading past the end throws.</summary>
internal sealed class RadioBits
{
	readonly byte[] data;
	readonly long end;
	long position;

	internal RadioBits( byte[] data, int start, int length )
	{
		if ( start < 0 || length < 0 || length > data.Length - start ) throw RadioReader.Invalid();
		this.data = data;
		position = start * 8L;
		end = position + length * 8L;
	}

	internal long Left => end - position;

	internal uint Read( int count )
	{
		if ( count > Left ) throw RadioReader.Invalid();
		ulong value = 0;
		int taken = 0;
		while ( taken < count )
		{
			int offset = (int)(position & 7), take = Math.Min( 8 - offset, count - taken );
			int piece = (data[position >> 3] >> (8 - offset - take)) & ((1 << take) - 1);
			value = (value << take) | (uint)piece;
			taken += take;
			position += take;
		}
		return (uint)value;
	}

	internal int Get( int count ) => (int)Read( count );
	internal bool Flag() => Read( 1 ) != 0;

	internal int Signed( int count )
	{
		int unused = 32 - count;
		return Get( count ) << unused >> unused;
	}

	internal void Skip( long count )
	{
		if ( count < 0 || count > Left ) throw RadioReader.Invalid();
		position += count;
	}

	internal void Back( int count ) => position -= count;

	internal void Align() => Skip( -position & 7 );

	internal void SkipFill()
	{
		int bytes = Get( 4 );
		if ( bytes == 15 ) bytes += Get( 8 ) - 1;
		Skip( bytes * 8L );
	}

	internal void SkipData()
	{
		Skip( 4 );
		bool aligned = Flag();
		int bytes = Get( 8 );
		if ( bytes == 255 ) bytes += Get( 8 );
		if ( aligned ) Align();
		Skip( bytes * 8L );
	}
}
