using System.Buffers.Binary;

namespace Overshoot;

/// <summary>Preflight the broadcaster's in-memory decoder. Unknown layouts
/// still get the file limit and the engine's normal codec checks.</summary>
internal static class RadioLimits
{
	const int MiB = 1024 * 1024;
	// 96 MiB of stereo PCM16 plus up to 48 MiB for the mono broadcast copy.
	// At 48 kHz this leaves room for 8 minutes and 44 seconds.
	internal const int FrameLimit = 24 * MiB;

	internal static string Extension( string path )
	{
		int dot = path.LastIndexOf( '.' );
		return dot < 0 ? "" : path[(dot + 1)..].ToLowerInvariant();
	}

	internal static bool Listed( string name ) => Extension( name ) is
		"mp3" or "ogg" or "oga" or "opus" or "aac" || MaybeLossless( name );

	/// <summary>An MP4 file can hold either AAC or Apple Lossless.</summary>
	internal static bool MaybeLossless( string path ) => Extension( path ) is
		"wav" or "wave" or "flac" or "aif" or "aiff" or "aifc" or "m4a" or "m4b" or "mp4";

	internal static long SizeLimit( string path ) => (MaybeLossless( path ) ? 96L : 32L) * MiB;

	internal static string SizeProblem( string path, long bytes ) => bytes <= 0 ?
		"File missing or empty. Refresh the list." : bytes <= SizeLimit( path ) ?
		null : $"File too large. Limit for this format is {SizeLimit( path ) / MiB} MiB.";

	internal static string Problem( string path, byte[] bytes )
	{
		if ( SizeProblem( path, bytes?.Length ?? 0 ) is { } error ) return error;
		if ( MaybeLossless( path ) ) return null;
		bool large = Extension( path ) is "ogg" or "oga" or "opus" ? LargeVorbis( bytes ) : LargeMp3( bytes );
		return large ? "Too much decoded audio. Choose a shorter track or a lower sample rate." : null;
	}

	static readonly int[] Mpeg1 = { 0, 32, 40, 48, 56, 64, 80, 96, 112, 128, 160, 192, 224, 256, 320 };
	static readonly int[] Mpeg2 = { 0, 8, 16, 24, 32, 40, 48, 56, 64, 80, 96, 112, 128, 144, 160 };
	static readonly int[] Rates = { 44100, 48000, 32000 };

	static bool LargeMp3( ReadOnlySpan<byte> data )
	{
		// Skip ID3v2 artwork using the four seven-bit size fields.
		while ( data.Length >= 10 && data[0] == 'I' && data[1] == 'D' && data[2] == '3' )
		{
			if ( (data[6] | data[7] | data[8] | data[9]) >= 128 ) break;
			int length = 10 + (data[6] << 21) + (data[7] << 14) + (data[8] << 7) + data[9];
			if ( data[3] == 4 && (data[5] & 16) != 0 ) length += 10;
			if ( length > data.Length ) return false;
			data = data[length..];
		}

		// Read the bitrate of each Layer III frame, including VBR without a seek table.
		int remaining = FrameLimit;
		while ( data.Length >= 4 )
		{
			int version = (data[1] >> 3) & 3, rate = (data[2] >> 2) & 3, index = data[2] >> 4;
			if ( data[0] != 255 || (data[1] & 0xe6) != 0xe2 || version == 1 || rate == 3 || index is 0 or 15 )
			{
				int next = data[1..].IndexOf( (byte)255 );
				if ( next < 0 ) break;
				data = data[(next + 1)..];
				continue;
			}
			int hz = Rates[rate] >> (version == 3 ? 0 : version == 2 ? 1 : 2);
			int samples = version == 3 ? 1152 : 576;
			int kbps = (version == 3 ? Mpeg1 : Mpeg2)[index];
			int length = samples * 125 * kbps / hz + ((data[2] >> 1) & 1);
			if ( length > data.Length ) break;
			remaining -= samples;
			if ( remaining < 0 ) return true;
			data = data[length..];
		}
		return false;
	}

	static bool LargeVorbis( ReadOnlySpan<byte> data )
	{
		long remaining = FrameLimit, channelsLeft = 2L * FrameLimit, last = 0;
		uint serial = 0;
		int channels = 0;
		while ( data.Length >= 27 && BinaryPrimitives.ReadUInt32BigEndian( data ) == 0x4f676753 && data[4] == 0 )
		{
			int header = 27 + data[26], length = header;
			if ( header > data.Length ) break;
			for ( int i = 27; i < header; ++i ) length += data[i];
			if ( length > data.Length ) break;
			var page = data[..length];
			data = data[length..];
			uint id = BinaryPrimitives.ReadUInt32LittleEndian( page[14..] );
			var packet = page[header..];
			// A chained stream starts a new per-channel granule count.
			if ( (page[5] & 2) != 0 && packet.Length >= 30 && packet[0] == 1 &&
				packet[1] == 'v' && packet[2] == 'o' && packet[3] == 'r' &&
				packet[4] == 'b' && packet[5] == 'i' && packet[6] == 's' )
			{
				serial = id;
				channels = packet[11];
				last = 0;
			}
			if ( channels == 0 || id != serial ) continue;
			long end = BinaryPrimitives.ReadInt64LittleEndian( page[6..] );
			if ( end <= last ) continue; // Header or unfinished packet.
			long frames = end - last;
			if ( frames > remaining || frames > channelsLeft / channels ) return true;
			remaining -= frames;
			channelsLeft -= frames * channels;
			last = end;
		}
		return false;
	}
}
