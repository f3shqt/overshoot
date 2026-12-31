namespace Overshoot;

internal static class RadioMp3
{
	const int TagHeaderLength = 10, TagFooterLength = 10, TagFooterVersion = 4, TagFooterFlag = 16;
	const int FrameHeaderLength = 4;
	const byte FrameSync = 255;
	const int Mpeg1 = 3, Mpeg2 = 2, ReservedVersion = 1;
	const int ReservedRate = 3, FreeBitrate = 0, ReservedBitrate = 15;
	const int BytesPerKilobit = 125;
	static readonly int[] Mpeg1Bitrates = { 0, 32, 40, 48, 56, 64, 80, 96, 112, 128, 160, 192, 224, 256, 320 };
	static readonly int[] Mpeg2Bitrates = { 0, 8, 16, 24, 32, 40, 48, 56, 64, 80, 96, 112, 128, 144, 160 };
	static readonly int[] Mpeg1Rates = { 44100, 48000, 32000 };

	internal static bool StartsWithFrame( ReadOnlySpan<byte> file )
	{
		var audio = SkipTags( file );
		// Some encoders pad the tag with zeros.
		while ( !audio.IsEmpty && audio[0] == 0 ) audio = audio[1..];
		return IsFrame( audio );
	}

	// Walks every frame because variable-bitrate files may lack a seek table.
	internal static bool ExceedsFrameLimit( ReadOnlySpan<byte> file )
	{
		int framesLeft = RadioLimits.FrameLimit;
		var data = SkipTags( file );
		while ( data.Length >= FrameHeaderLength )
		{
			if ( !IsFrame( data ) )
			{
				int bytesToNextSync = data[1..].IndexOf( FrameSync );
				if ( bytesToNextSync < 0 ) return false;
				data = data[(bytesToNextSync + 1)..];
				continue;
			}
			var (length, frames) = MeasureFrame( data );
			if ( length > data.Length ) return false;
			framesLeft -= frames;
			if ( framesLeft < 0 ) return true;
			data = data[length..];
		}
		return false;
	}

	static ReadOnlySpan<byte> SkipTags( ReadOnlySpan<byte> data )
	{
		while ( data.Length >= TagHeaderLength && data.HasTag( "ID3" ) )
		{
			bool validLength = (data[6] | data[7] | data[8] | data[9]) < 128;
			if ( !validLength ) break;
			int length = TagHeaderLength + (data[6] << 21) + (data[7] << 14) + (data[8] << 7) + data[9];
			if ( data[3] == TagFooterVersion && (data[5] & TagFooterFlag) != 0 ) length += TagFooterLength;
			data = data[Math.Min( length, data.Length )..];
		}
		return data;
	}

	static int Version( ReadOnlySpan<byte> frame ) => (frame[1] >> 3) & 3;
	static int BitrateIndex( ReadOnlySpan<byte> frame ) => frame[2] >> 4;
	static int RateIndex( ReadOnlySpan<byte> frame ) => (frame[2] >> 2) & 3;
	static int Padding( ReadOnlySpan<byte> frame ) => (frame[2] >> 1) & 1;

	static bool IsFrame( ReadOnlySpan<byte> data )
	{
		if ( data.Length < FrameHeaderLength ) return false;
		bool syncedLayer3 = data[0] == FrameSync && (data[1] & 0xe6) == 0xe2;
		return syncedLayer3 && Version( data ) != ReservedVersion && RateIndex( data ) != ReservedRate &&
			BitrateIndex( data ) is not (FreeBitrate or ReservedBitrate);
	}

	static (int Length, int Frames) MeasureFrame( ReadOnlySpan<byte> frame )
	{
		int version = Version( frame );
		bool isMpeg1 = version == Mpeg1;
		int rateHalvings = isMpeg1 ? 0 : version == Mpeg2 ? 1 : 2;
		int rate = Mpeg1Rates[RateIndex( frame )] >> rateHalvings;
		int frames = isMpeg1 ? 1152 : 576;
		int kilobitsPerSecond = (isMpeg1 ? Mpeg1Bitrates : Mpeg2Bitrates)[BitrateIndex( frame )];
		return (frames * BytesPerKilobit * kilobitsPerSecond / rate + Padding( frame ), frames);
	}
}
