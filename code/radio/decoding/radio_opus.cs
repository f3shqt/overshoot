using static System.Buffers.Binary.BinaryPrimitives;

namespace Overshoot;

internal readonly record struct OpusPacket( ReadOnlyMemory<byte> Data, int Frames );

// One Ogg Opus stream as laid out in RFC 7845, channel mapping family 0.
internal sealed class RadioOpus
{
	// Opus always decodes at 48 kHz. The rate in its header only describes the original recording.
	internal const int Rate = 48000;
	internal const int LongestPacketFrames = Rate * 120 / 1000;
	internal const string IdentificationTag = "OpusHead";
	const string CommentsTag = "OpusTags";
	const int IdentificationLength = 19, MaxCompatibleVersion = 15, MaxChannels = 2;
	const int EmptyCommentsLength = 16;
	const float GainUnitsPerDecade = 5120;
	const int MaxPacketLength = 61440, MaxFrameLength = 1275;
	const int NoPacketFinished = -1;

	int serial, pagesRead, pendingLength, decodedFrames;
	bool hasComments;
	readonly List<ReadOnlyMemory<byte>> pendingParts = new();
	readonly List<OpusPacket> packets = new();

	internal int Channels { get; private set; }
	internal int PreSkip { get; private set; }
	internal int EndFrame { get; private set; }
	internal float Gain { get; private set; }
	internal IReadOnlyList<OpusPacket> Packets => packets;

	internal RadioOpus( ReadOnlyMemory<byte> file )
	{
		if ( RadioLimits.SizeProblem( RadioFormat.Ogg, file.Length ) != null ) throw new MalformedAudioException();
		while ( !file.IsEmpty )
		{
			if ( !OggPage.TryRead( file, out var page ) ) throw new MalformedAudioException();
			file = file[page.Length..];
			if ( page.EndsStream != file.IsEmpty ) throw new MalformedAudioException();
			ReadPage( page );
		}
		if ( EndFrame == 0 ) throw new MalformedAudioException();
	}

	void ReadPage( OggPage page )
	{
		bool isFirst = pagesRead == 0;
		if ( isFirst ) serial = page.Serial;
		if ( page.HasUnknownFlags || page.StartsStream != isFirst || page.ContinuesPacket != (pendingLength != 0) ||
			page.Serial != serial || page.Sequence != pagesRead || !page.HasValidChecksum ) throw new MalformedAudioException();
		if ( hasComments ) ReadAudioPage( page );
		else ReadHeaderPage( page, isFirst );
		pagesRead++;
	}

	void ReadHeaderPage( OggPage page, bool isFirst )
	{
		var parts = page.PacketParts().ToList();
		if ( parts.Count != 1 || page.EndsStream ) throw new MalformedAudioException();
		var part = parts[0];
		if ( !part.EndsPacket )
		{
			if ( isFirst ) throw new MalformedAudioException();
			AddPending( part );
		}
		else if ( isFirst ) ReadIdentification( part.Data.Span );
		else
		{
			CheckComments( CompletePacket( part ).Span );
			hasComments = true;
		}
		if ( page.EndFrame != (part.EndsPacket ? 0 : NoPacketFinished) ) throw new MalformedAudioException();
	}

	void ReadAudioPage( OggPage page )
	{
		int framesBefore = decodedFrames, partCount = 0;
		foreach ( var part in page.PacketParts() )
		{
			partCount++;
			if ( pendingLength + part.Data.Length > MaxPacketLength ) throw new MalformedAudioException();
			if ( part.EndsPacket ) AddPacket( CompletePacket( part ) );
			else if ( page.EndsStream ) throw new MalformedAudioException();
			else AddPending( part );
		}
		if ( partCount == 0 ) throw new MalformedAudioException();

		if ( page.EndsStream )
		{
			if ( page.EndFrame < framesBefore || page.EndFrame > decodedFrames || page.EndFrame <= PreSkip ) throw new MalformedAudioException();
			EndFrame = (int)page.EndFrame;
		}
		else if ( page.EndFrame != (decodedFrames == framesBefore ? NoPacketFinished : decodedFrames) ) throw new MalformedAudioException();
	}

	void AddPending( OggPacketPart part )
	{
		pendingParts.Add( part.Data );
		pendingLength += part.Data.Length;
	}

	ReadOnlyMemory<byte> CompletePacket( OggPacketPart lastPart )
	{
		if ( pendingLength == 0 ) return lastPart.Data;
		AddPending( lastPart );
		var packet = new byte[pendingLength];
		int copied = 0;
		foreach ( var part in pendingParts )
		{
			part.Span.CopyTo( packet.AsSpan( copied ) );
			copied += part.Length;
		}
		pendingParts.Clear();
		pendingLength = 0;
		return packet;
	}

	void AddPacket( ReadOnlyMemory<byte> packet )
	{
		int frames = CountFrames( packet.Span );
		decodedFrames += frames;
		if ( decodedFrames > RadioLimits.FrameLimit ) throw new MalformedAudioException();
		packets.Add( new( packet, frames ) );
	}

	void ReadIdentification( ReadOnlySpan<byte> packet )
	{
		if ( packet.Length < IdentificationLength || !packet.HasTag( IdentificationTag ) ) throw new MalformedAudioException();
		int version = packet[8], mappingFamily = packet[18];
		Channels = packet[9];
		PreSkip = ReadUInt16LittleEndian( packet[10..] );
		Gain = MathF.Pow( 10, ReadInt16LittleEndian( packet[16..] ) / GainUnitsPerDecade );
		if ( version is < 1 or > MaxCompatibleVersion || Channels is < 1 or > MaxChannels || mappingFamily != 0 ) throw new MalformedAudioException();
	}

	static void CheckComments( ReadOnlySpan<byte> packet )
	{
		if ( packet.Length < EmptyCommentsLength || !packet.HasTag( CommentsTag ) ) throw new MalformedAudioException();
		var rest = SkipText( packet[CommentsTag.Length..] );
		if ( rest.Length < sizeof( int ) ) throw new MalformedAudioException();
		int count = ReadInt32LittleEndian( rest );
		rest = rest[sizeof( int )..];
		if ( count < 0 || count > rest.Length / sizeof( int ) ) throw new MalformedAudioException();
		for ( int i = 0; i < count; i++ ) rest = SkipText( rest );
	}

	static ReadOnlySpan<byte> SkipText( ReadOnlySpan<byte> data )
	{
		if ( data.Length < sizeof( int ) ) throw new MalformedAudioException();
		int length = ReadInt32LittleEndian( data );
		data = data[sizeof( int )..];
		if ( length < 0 || length > data.Length ) throw new MalformedAudioException();
		return data[length..];
	}

	// Packet layout from RFC 6716, section 3. Inner lengths are checked before the engine sees the packet.
	static int CountFrames( ReadOnlySpan<byte> packet )
	{
		const int OneFrame = 0, TwoVariableFrames = 2, CountedFrames = 3;
		const int CountMask = 63, PaddingFlag = 64, VariableFlag = 128;

		int configuration = RadioBytes.TakeByte( ref packet );
		int packing = configuration & 3, framesEach = FramesPerOpusFrame( configuration >> 3 );
		int opusFrames = packing == OneFrame ? 1 : 2;
		bool variableLengths = packing == TwoVariableFrames;
		if ( packing == CountedFrames )
		{
			int layout = RadioBytes.TakeByte( ref packet );
			opusFrames = layout & CountMask;
			if ( opusFrames == 0 || opusFrames * framesEach > LongestPacketFrames ) throw new MalformedAudioException();
			variableLengths = (layout & VariableFlag) != 0;
			if ( (layout & PaddingFlag) != 0 ) RemovePadding( ref packet );
		}

		int remaining = packet.Length, framesSharingRemainder = opusFrames;
		if ( variableLengths )
		{
			remaining = LengthOfLastFrame( packet, opusFrames );
			framesSharingRemainder = 1;
		}
		if ( remaining < 0 || remaining % framesSharingRemainder != 0 || remaining / framesSharingRemainder > MaxFrameLength )
			throw new MalformedAudioException();
		return opusFrames * framesEach;
	}

	static int FramesPerOpusFrame( int configuration )
	{
		const int FirstHybrid = 12, FirstCelt = 16;
		if ( configuration >= FirstCelt ) return 120 << (configuration & 3);
		if ( configuration >= FirstHybrid ) return 480 << (configuration & 1);
		int silkLength = configuration & 3;
		return silkLength == 3 ? 2880 : 480 << silkLength;
	}

	static void RemovePadding( ref ReadOnlySpan<byte> packet )
	{
		const int Continued = 255;
		int padding = 0, length;
		do
		{
			length = RadioBytes.TakeByte( ref packet );
			padding += length == Continued ? Continued - 1 : length;
		} while ( length == Continued );
		if ( padding > packet.Length ) throw new MalformedAudioException();
		packet = packet[..^padding];
	}

	static int LengthOfLastFrame( ReadOnlySpan<byte> packet, int opusFrames )
	{
		const int FirstTwoByteLength = 252;
		int otherFramesLength = 0;
		for ( int i = 1; i < opusFrames; i++ )
		{
			int length = RadioBytes.TakeByte( ref packet );
			if ( length >= FirstTwoByteLength ) length += 4 * RadioBytes.TakeByte( ref packet );
			otherFramesLength += length;
		}
		return packet.Length - otherFramesLength;
	}
}
