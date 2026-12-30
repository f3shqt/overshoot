using static System.Buffers.Binary.BinaryPrimitives;

namespace Overshoot;

// Single, zero-origin Ogg Opus stream (RFC 7845, mapping family 0).
// Use 48 kHz frame counts per channel, irrespective of the input rate in OpusHead.
internal sealed class RadioOpus
{
	internal int Channels { get; private set; }
	internal int PreSkip { get; private set; }
	internal int EndFrame { get; private set; }
	internal float Gain { get; private set; }
	internal List<ReadOnlyMemory<byte>> Packets { get; } = new();
	internal List<int> Samples { get; } = new();

	const int MaxPacket = 61440;
	static readonly uint[] Table = ChecksumTable();

	static InvalidOperationException Invalid() => new( "Invalid or unsupported Ogg Opus stream." );

	static uint[] ChecksumTable()
	{
		var table = new uint[256];
		for ( uint i = 0; i < 256; i++ )
		{
			uint n = i << 24;
			for ( int b = 0; b < 8; b++ ) n = (n << 1) ^ ((n >> 31) * 0x04c11db7u);
			table[i] = n;
		}
		return table;
	}

	static void Verify( ReadOnlySpan<byte> page )
	{
		uint crc = 0;
		for ( int i = 0; i < page.Length; i++ )
			crc = (crc << 8) ^ Table[(crc >> 24) ^ (i is >= 22 and < 26 ? 0u : page[i])];
		if ( crc != ReadUInt32LittleEndian( page[22..] ) ) throw Invalid();
	}

	void Header( ReadOnlySpan<byte> packet )
	{
		if ( packet.Length < 19 || ReadUInt64BigEndian( packet ) != 0x4f70757348656164UL || // OpusHead
			packet[8] is < 1 or > 15 || packet[9] is < 1 or > 2 || packet[18] != 0 ) throw Invalid();
		Channels = packet[9];
		PreSkip = ReadUInt16LittleEndian( packet[10..] );
		Gain = MathF.Pow( 10, ReadInt16LittleEndian( packet[16..] ) / 5120f );
	}

	static void Comments( ReadOnlySpan<byte> packet )
	{
		if ( packet.Length < 16 || ReadUInt64BigEndian( packet ) != 0x4f70757354616773UL ) throw Invalid(); // OpusTags
		int vendor = ReadInt32LittleEndian( packet[8..] );
		if ( vendor < 0 || vendor > packet.Length - 16 ) throw Invalid();
		int count = ReadInt32LittleEndian( packet[(12 + vendor)..] );
		packet = packet[(16 + vendor)..];
		if ( count < 0 || count > packet.Length / 4 ) throw Invalid();
		for ( int i = 0; i < count; ++i )
		{
			if ( packet.Length < 4 ) throw Invalid();
			int size = ReadInt32LittleEndian( packet );
			if ( size < 0 || size > packet.Length - 4 ) throw Invalid();
			packet = packet[(4 + size)..];
		}
	}

	// RFC 6716 section 3. Parse frame packing before passing a packet to the decoder.
	static int Duration( ReadOnlySpan<byte> packet )
	{
		if ( packet.IsEmpty ) throw Invalid();
		int config = packet[0] >> 3, code = packet[0] & 3;
		int frame = config >= 16 ? 120 << (config & 3) : config >= 12 ? 480 << (config & 1) :
			(config & 3) == 3 ? 2880 : 480 << (config & 3);
		int count = code == 0 ? 1 : 2;
		bool variable = code == 2;
		int pos = 1, end = packet.Length;
		if ( code == 3 )
		{
			if ( pos >= end ) throw Invalid();
			int flags = packet[pos++];
			count = flags & 63;
			if ( count == 0 || count * frame > 5760 ) throw Invalid();
			variable = (flags & 128) != 0;
			if ( (flags & 64) != 0 )
			{
				int n;
				do
				{
					if ( pos >= end ) throw Invalid();
					n = packet[pos++];
					end -= n == 255 ? 254 : n;
				} while ( n == 255 );
			}
		}
		if ( variable )
		{
			for ( int i = 1; i < count; i++ )
			{
				if ( pos >= end ) throw Invalid();
				int size = packet[pos++];
				if ( size >= 252 )
				{
					if ( pos >= end ) throw Invalid();
					size += 4 * packet[pos++];
				}
				end -= size;
			}
		}
		int remaining = end - pos, divisor = variable ? 1 : count;
		if ( remaining < 0 || remaining % divisor != 0 || remaining / divisor > 1275 ) throw Invalid();
		return count * frame;
	}

	internal static RadioOpus Parse( byte[] bytes )
	{
		if ( bytes == null || bytes.Length is < 27 or > 32 * 1024 * 1024 ) throw Invalid();
		var result = new RadioOpus();
		var parts = new List<ReadOnlyMemory<byte>>();
		int serial = 0, sequence = 0, split = 0, decoded = 0;
		bool tags = false;
		for ( int offset = 0; offset < bytes.Length; )
		{
			var page = bytes.AsSpan( offset );
			if ( page.Length < 27 || ReadUInt32BigEndian( page ) != 0x4f676753 || page[4] != 0 ) throw Invalid();
			int flags = page[5], segments = page[26];
			bool first = sequence == 0, final = (flags & 4) != 0;
			if ( first ) serial = ReadInt32LittleEndian( page[14..] );
			if ( (flags & ~7) != 0 || ((flags & 2) != 0) != first || ((flags & 1) != 0) != (split != 0) ||
				segments == 0 || page.Length < 27 + segments || ReadInt32LittleEndian( page[14..] ) != serial ||
				ReadInt32LittleEndian( page[18..] ) != sequence++ ) throw Invalid();
			int start = 27 + segments, length = start;
			for ( int i = 0; i < segments; i++ ) length += page[27 + i];
			if ( length > page.Length || final != (length == page.Length) ) throw Invalid();
			Verify( page[..length] );

			long granule = ReadInt64LittleEndian( page[6..] );
			int before = decoded, pos = start;
			bool header = !tags;
			for ( int i = 0; i < segments; ++i )
			{
				pos += page[27 + i];
				bool ends = page[27 + i] < 255;
				if ( !ends && i + 1 < segments ) continue;
				ReadOnlyMemory<byte> packet = bytes.AsMemory( offset + start, pos - start );
				start = pos;
				if ( tags && split + packet.Length > MaxPacket ) throw Invalid();
				if ( !ends )
				{
					if ( first || final ) throw Invalid();
					parts.Add( packet );
					split += packet.Length;
					continue;
				}
				// Only packets spanning a page boundary require a copy.
				if ( split != 0 )
				{
					var joined = new byte[split + packet.Length];
					int copied = 0;
					foreach ( var part in parts )
					{
						part.Span.CopyTo( joined.AsSpan( copied ) );
						copied += part.Length;
					}
					packet.Span.CopyTo( joined.AsSpan( copied ) );
					packet = joined;
					parts.Clear();
					split = 0;
				}
				if ( header )
				{
					if ( i + 1 != segments || final ) throw Invalid();
					if ( first ) result.Header( packet.Span );
					else { Comments( packet.Span ); tags = true; }
					continue;
				}
				int duration = Duration( packet.Span );
				decoded += duration;
				if ( decoded > RadioLimits.FrameLimit ) throw Invalid();
				result.Packets.Add( packet );
				result.Samples.Add( duration );
			}
			if ( final )
			{
				if ( granule < before || granule > decoded || granule <= result.PreSkip ) throw Invalid();
				result.EndFrame = (int)granule;
			}
			else if ( granule != (header ? (split == 0 ? 0 : -1) : decoded == before ? -1 : decoded) ) throw Invalid();
			offset += length;
		}
		if ( result.EndFrame == 0 ) throw Invalid();
		return result;
	}
}
