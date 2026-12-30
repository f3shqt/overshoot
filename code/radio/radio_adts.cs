namespace Overshoot;

/// <summary>A bare .aac file: every packet has its own small header and there is no index.</summary>
internal static class RadioAdts
{
	const int HeaderBytes = 7, ChecksumBytes = 2, Sync = 0xfff;

	internal static RadioPackets Open( byte[] file )
	{
		var packets = new List<RadioPacket>();
		byte[] setup = null;
		for ( int at = AfterTag( file ); at < file.Length; )
		{
			var bits = new RadioBits( file, at, file.Length - at );
			if ( bits.Get( 12 ) != Sync ) throw RadioReader.Invalid();
			bits.Skip( 3 );
			int header = bits.Flag() ? HeaderBytes : HeaderBytes + ChecksumBytes;
			int profile = bits.Get( 2 ) + 1, rate = bits.Get( 4 );
			bits.Skip( 1 );
			int channels = bits.Get( 3 );
			bits.Skip( 4 );
			int size = bits.Get( 13 );
			bits.Skip( 11 );
			bool single = bits.Get( 2 ) == 0;
			if ( !single || size < header || size > file.Length - at ) throw RadioReader.Invalid();
			var described = new[] { (byte)(profile << 3 | rate >> 1), (byte)(rate << 7 | channels << 3) };
			setup ??= described;
			if ( !setup.SequenceEqual( described ) ) throw RadioReader.Invalid();
			packets.Add( new( at + header, size - header ) );
			at += size;
		}
		return packets.Count > 0 ? new( file, RadioCodec.Aac, setup, packets ) : throw RadioReader.Invalid();
	}

	static int AfterTag( byte[] file )
	{
		if ( file.Length < 10 || file[0] != 'I' || file[1] != 'D' || file[2] != '3' ) return 0;
		return 10 + (file[6] << 21 | file[7] << 14 | file[8] << 7 | file[9]);
	}
}
