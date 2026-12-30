using System.IO;
using System.IO.Compression;

namespace Overshoot;

/// <summary>Compressed bytes with a checksum in front. Saves and snapshots both use it, so a cut off or altered
/// payload is noticed before anything reads it.</summary>
public static class Blob
{
	public const int MaxPacked = 4 * 1024 * 1024, MaxRaw = 16 * 1024 * 1024;

	public static ulong Hash( ReadOnlySpan<byte> data, ulong seed = 14695981039346656037 )
	{
		foreach ( byte b in data ) seed = (seed ^ b) * 1099511628211;
		return seed;
	}

	public static byte[] Pack( byte[] raw )
	{
		using var stream = new MemoryStream();
		using ( var head = new BinaryWriter( stream, System.Text.Encoding.UTF8, true ) )
		{
			head.Write( Hash( raw ) );
			head.Write( raw.Length );
		}
		using ( var zip = new DeflateStream( stream, CompressionLevel.Optimal, true ) ) zip.Write( raw, 0, raw.Length );
		return stream.ToArray();
	}

	/// <summary>Null for anything damaged. The declared size is a hard limit, so a small payload cannot unpack to gigabytes.</summary>
	public static byte[] Unpack( byte[] packed )
	{
		if ( packed == null || packed.Length is < 13 or > MaxPacked ) return null;
		try
		{
			ulong hash = BitConverter.ToUInt64( packed, 0 );
			int length = BitConverter.ToInt32( packed, 8 );
			if ( length is < 1 or > MaxRaw ) return null;
			using var zip = new DeflateStream( new MemoryStream( packed, 12, packed.Length - 12 ), CompressionMode.Decompress );
			using var raw = new MemoryStream();
			var block = new byte[16384];
			for ( int n; (n = zip.Read( block, 0, block.Length )) > 0; )
			{
				if ( raw.Length + n > length ) return null;
				raw.Write( block, 0, n );
			}
			var data = raw.ToArray();
			return data.Length == length && Hash( data ) == hash ? data : null;
		}
		catch ( Exception ) { return null; }
	}
}
