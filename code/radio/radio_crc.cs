namespace Overshoot;

internal sealed class RadioCrc
{
	const int RegisterBits = 32;
	const uint TopBit = 1u << (RegisterBits - 1);

	readonly uint[] table = new uint[256];
	readonly int unusedBits;

	internal RadioCrc( int width, uint polynomial )
	{
		unusedBits = RegisterBits - width;
		uint alignedPolynomial = polynomial << unusedBits;
		for ( uint value = 0; value < table.Length; value++ )
		{
			uint register = value << (RegisterBits - 8);
			for ( int bit = 0; bit < 8; bit++ )
				register = (register << 1) ^ ((register & TopBit) != 0 ? alignedPolynomial : 0);
			table[value] = register;
		}
	}

	internal uint Compute( ReadOnlySpan<byte> data ) => Checksum( Append( 0, data ) );

	internal uint Append( uint register, ReadOnlySpan<byte> data )
	{
		foreach ( byte value in data )
			register = (register << 8) ^ table[(register >> (RegisterBits - 8)) ^ value];
		return register;
	}

	internal uint Checksum( uint register ) => register >> unusedBits;
}
