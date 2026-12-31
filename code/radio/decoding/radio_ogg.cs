using static System.Buffers.Binary.BinaryPrimitives;

namespace Overshoot;

internal enum OggCodec { NotOgg, Unsupported, Vorbis, Opus }

internal readonly record struct OggPacketPart( ReadOnlyMemory<byte> Data, bool EndsPacket );

// Field offsets follow RFC 3533, section 6.
internal readonly struct OggPage
{
	internal const int FixedHeaderLength = 27;
	const int ChecksumOffset = 22, SegmentCountOffset = 26;
	const int ContinuesPacketFlag = 1, StartsStreamFlag = 2, EndsStreamFlag = 4;
	const int KnownFlags = ContinuesPacketFlag | StartsStreamFlag | EndsStreamFlag;
	const int FullSegment = 255;
	static readonly RadioCrc PageCrc = new( 32, 0x04c11db7 );
	static readonly byte[] BlankChecksum = new byte[sizeof( uint )];

	readonly ReadOnlyMemory<byte> bytes;

	OggPage( ReadOnlyMemory<byte> bytes ) => this.bytes = bytes;

	int Flags => bytes.Span[5];
	internal bool HasUnknownFlags => (Flags & ~KnownFlags) != 0;
	internal bool ContinuesPacket => (Flags & ContinuesPacketFlag) != 0;
	internal bool StartsStream => (Flags & StartsStreamFlag) != 0;
	internal bool EndsStream => (Flags & EndsStreamFlag) != 0;
	internal long EndFrame => ReadInt64LittleEndian( bytes.Span[6..] );
	internal int Serial => ReadInt32LittleEndian( bytes.Span[14..] );
	internal int Sequence => ReadInt32LittleEndian( bytes.Span[18..] );
	internal int Length => bytes.Length;
	internal ReadOnlyMemory<byte> Body => bytes[HeaderLength( bytes.Span )..];
	int SegmentCount => bytes.Span[SegmentCountOffset];

	internal bool HasValidChecksum
	{
		get
		{
			var page = bytes.Span;
			uint register = PageCrc.Append( 0, page[..ChecksumOffset] );
			register = PageCrc.Append( register, BlankChecksum );
			register = PageCrc.Append( register, page[SegmentCountOffset..] );
			return PageCrc.Checksum( register ) == ReadUInt32LittleEndian( page[ChecksumOffset..] );
		}
	}

	internal static bool HasFixedHeader( ReadOnlySpan<byte> data ) =>
		data.Length >= FixedHeaderLength && data.HasTag( "OggS" ) && data[4] == 0;

	internal static int HeaderLength( ReadOnlySpan<byte> page ) => FixedHeaderLength + page[SegmentCountOffset];

	internal static bool TryRead( ReadOnlyMemory<byte> data, out OggPage page )
	{
		page = default;
		var header = data.Span;
		if ( !HasFixedHeader( header ) ) return false;
		int headerLength = HeaderLength( header ), length = headerLength;
		if ( headerLength > data.Length ) return false;
		for ( int i = FixedHeaderLength; i < headerLength; i++ ) length += header[i];
		if ( length > data.Length ) return false;
		page = new( data[..length] );
		return true;
	}

	internal IEnumerable<OggPacketPart> PacketParts()
	{
		var body = Body;
		int start = 0, end = 0;
		for ( int i = 0; i < SegmentCount; i++ )
		{
			int segmentLength = bytes.Span[FixedHeaderLength + i];
			end += segmentLength;
			bool endsPacket = segmentLength < FullSegment, endsPage = i + 1 == SegmentCount;
			if ( !endsPacket && !endsPage ) continue;
			yield return new( body[start..end], endsPacket );
			start = end;
		}
	}
}

internal static class RadioOgg
{
	const string VorbisIdentification = "\u0001vorbis";
	const int VorbisIdentificationLength = 30, VorbisChannelsOffset = 11;

	internal static OggCodec IdentifyCodec( ReadOnlySpan<byte> file )
	{
		if ( file.Length <= OggPage.FixedHeaderLength || !OggPage.HasFixedHeader( file ) ) return OggCodec.NotOgg;
		var firstPacket = file[Math.Min( OggPage.HeaderLength( file ), file.Length )..];
		if ( firstPacket.HasTag( RadioOpus.IdentificationTag ) ) return OggCodec.Opus;
		return firstPacket.HasTag( VorbisIdentification ) ? OggCodec.Vorbis : OggCodec.Unsupported;
	}

	internal static bool VorbisExceedsFrameLimit( ReadOnlyMemory<byte> file )
	{
		long framesLeft = RadioLimits.FrameLimit, samplesLeft = 2L * RadioLimits.FrameLimit, previousEndFrame = 0;
		int serial = 0, channels = 0;
		while ( OggPage.TryRead( file, out var page ) )
		{
			file = file[page.Length..];
			var body = page.Body.Span;
			bool startsChainedStream = page.StartsStream && body.Length >= VorbisIdentificationLength && body.HasTag( VorbisIdentification );
			if ( startsChainedStream )
			{
				serial = page.Serial;
				channels = body[VorbisChannelsOffset];
				previousEndFrame = 0;
			}
			if ( channels == 0 || page.Serial != serial ) continue;
			bool finishesNoAudio = page.EndFrame <= previousEndFrame;
			if ( finishesNoAudio ) continue;
			long frames = page.EndFrame - previousEndFrame;
			if ( frames > framesLeft || frames > samplesLeft / channels ) return true;
			framesLeft -= frames;
			samplesLeft -= frames * channels;
			previousEndFrame = page.EndFrame;
		}
		return false;
	}
}
