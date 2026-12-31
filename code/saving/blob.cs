using System.IO;
using System.IO.Compression;

namespace Overshoot;

public static class Blob
{
	public const int MaxPackedBytes = 4 * 1024 * 1024;
	const int MaxContentBytes = 16 * 1024 * 1024;
	const int ReadBlockBytes = 16 * 1024;
	const int HeaderBytes = sizeof( ulong ) + sizeof( int );
	const ulong FnvOffsetBasis = 14695981039346656037, FnvPrime = 1099511628211;

	public static ulong Checksum( ReadOnlySpan<byte> data )
	{
		ulong checksum = FnvOffsetBasis;
		foreach ( byte value in data ) checksum = (checksum ^ value) * FnvPrime;
		return checksum;
	}

	public static byte[] Pack( byte[] content )
	{
		using var packed = new MemoryStream();
		using ( var header = new BinaryWriter( packed, System.Text.Encoding.UTF8, leaveOpen: true ) )
		{
			header.Write( Checksum( content ) );
			header.Write( content.Length );
		}
		using ( var deflate = new DeflateStream( packed, CompressionLevel.Optimal, leaveOpen: true ) ) deflate.Write( content, 0, content.Length );
		return packed.ToArray();
	}

	public static byte[] UnpackOrNull( byte[] packed )
	{
		if ( packed == null || packed.Length is <= HeaderBytes or > MaxPackedBytes ) return null;
		try
		{
			ulong checksum = BitConverter.ToUInt64( packed, 0 );
			int contentBytes = BitConverter.ToInt32( packed, sizeof( ulong ) );
			if ( contentBytes is < 1 or > MaxContentBytes ) return null;
			var content = InflateOrNull( packed, contentBytes );
			bool intact = content?.Length == contentBytes && Checksum( content ) == checksum;
			return intact ? content : null;
		}
		catch ( Exception ) { return null; }
	}

	// Stops at the limit while inflating, so a small hostile payload cannot fill the memory.
	static byte[] InflateOrNull( byte[] packed, int maxContentBytes )
	{
		using var deflated = new MemoryStream( packed, HeaderBytes, packed.Length - HeaderBytes );
		using var inflate = new DeflateStream( deflated, CompressionMode.Decompress );
		using var content = new MemoryStream();
		var block = new byte[ReadBlockBytes];
		for ( int count; (count = inflate.Read( block, 0, block.Length )) > 0; )
		{
			if ( content.Length + count > maxContentBytes ) return null;
			content.Write( block, 0, count );
		}
		return content.ToArray();
	}
}
