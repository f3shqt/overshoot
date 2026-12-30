namespace Overshoot;

/// <summary>Decodes one local file to mono in batches, so a new selection can stop it halfway.</summary>
internal abstract class RadioReader
{
	internal int Rate { get; private protected set; }

	/// <summary>Null asks for another turn. The finished track comes back all at once.</summary>
	internal abstract short[] ReadChunk();

	internal static InvalidOperationException Invalid() => new( "Invalid or unsupported audio stream." );

	/// <summary>Null for formats that decode in one go.</summary>
	internal static RadioReader Open( string extension, byte[] bytes ) => extension switch
	{
		"flac" => new RadioFlac.Reader( bytes ),
		"aac" => new RadioAac( RadioAdts.Open( bytes ) ),
		"m4a" or "m4b" or "mp4" => OpenMp4( RadioMp4.Open( bytes ) ),
		_ => null
	};

	static RadioReader OpenMp4( RadioPackets packets ) => packets.Codec == RadioCodec.AppleLossless ? new RadioAlac( packets ) : new RadioAac( packets );
}

internal enum RadioCodec { Aac, AppleLossless }

/// <summary>A track that is still compressed. Lead and Length count samples at the rate Timescale.</summary>
internal sealed record RadioPackets( byte[] File, RadioCodec Codec, byte[] Setup, IReadOnlyList<RadioPacket> List )
{
	internal int Timescale { get; init; }
	/// <summary>Silence the encoder put in front.</summary>
	internal long Lead { get; init; }
	/// <summary>Zero when the file does not say.</summary>
	internal long Length { get; init; }

	internal RadioBits Bits( int index ) => new( File, List[index].Start, List[index].Size );
}

internal readonly record struct RadioPacket( int Start, int Size );

/// <summary>Turns packets into one mono track and cuts the silence an encoder adds at both ends.</summary>
internal abstract class RadioPacketReader( RadioPackets packets ) : RadioReader
{
	const int Batch = 192;
	short[] output = Array.Empty<short>();
	int next, written;

	private protected RadioPackets Packets => packets;

	/// <summary>Decode one packet and hand every finished sample to Write.</summary>
	private protected abstract void Decode( RadioBits bits );

	internal override short[] ReadChunk()
	{
		for ( int stop = Math.Min( next + Batch, packets.List.Count ); next < stop; next++ ) Decode( packets.Bits( next ) );
		return next < packets.List.Count ? null : Trimmed();
	}

	private protected void Write( ReadOnlySpan<short> mono )
	{
		if ( mono.Length > RadioLimits.FrameLimit - written ) throw Invalid();
		if ( written + mono.Length > output.Length ) Array.Resize( ref output, Math.Min( RadioLimits.FrameLimit, Math.Max( written + mono.Length, output.Length * 2 ) ) );
		mono.CopyTo( output.AsSpan( written ) );
		written += mono.Length;
	}

	short[] Trimmed()
	{
		double scale = packets.Timescale > 0 ? Rate / (double)packets.Timescale : 1;
		long lead = (long)Math.Round( packets.Lead * scale ), length = (long)Math.Round( packets.Length * scale );
		if ( lead < 0 || lead >= written ) lead = 0;
		if ( length <= 0 || length > written - lead ) length = written - lead;
		return output.AsSpan( (int)lead, (int)length ).ToArray();
	}
}
