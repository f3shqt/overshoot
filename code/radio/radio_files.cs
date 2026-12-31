using System.Threading.Tasks;

namespace Overshoot;

internal static class RadioFiles
{
	internal static async Task<RadioPcm> Load( string folder, string file, Func<bool> active )
	{
		try
		{
			if ( !RadioLimits.Listed( file ) || !IsPlainFileName( file ) ) return RadioPcm.Fail( "Unsupported file." );
			var format = RadioLimits.FormatOf( file );
			string path = $"{folder}/{file}";
			var data = FileSystem.Data;
			if ( !data.FileExists( path ) ) return RadioPcm.Fail( "File missing. Refresh the list." );
			if ( RadioLimits.SizeProblem( format, data.FileSize( path ) ) is { } problem ) return RadioPcm.Fail( problem );
			var bytes = await data.ReadAllBytesAsync( path );
			if ( !active() ) return null;
			if ( RadioLimits.SizeProblem( format, bytes?.Length ?? 0 ) is { } changedProblem ) return RadioPcm.Fail( changedProblem );
			return format switch
			{
				RadioFormat.Flac => await DecodeFlac( bytes, active ),
				RadioFormat.Wave => await GameTask.RunInThreadAsync( () => MakeSafeForSpeakers( RadioWave.Decode( bytes ) ) ),
				RadioFormat.Aiff => await GameTask.RunInThreadAsync( () => MakeSafeForSpeakers( RadioAiff.Decode( bytes ) ) ),
				_ => await DecodeCompressed( format, bytes, active )
			};
		}
		catch ( Exception )
		{
			return RadioPcm.Fail( "Couldn’t decode this file." );
		}
	}

	static bool IsPlainFileName( string file ) =>
		!file.StartsWith( "." ) && !file.Contains( '/' ) && !file.Contains( '\\' ) && !file.Contains( ':' );

	static RadioPcm MakeSafeForSpeakers( (short[] Mono, int Rate) audio ) => RadioPcm.MakeSafeForSpeakers( audio.Mono, audio.Rate );

	static async Task<RadioPcm> DecodeFlac( byte[] bytes, Func<bool> active )
	{
		var flac = new RadioFlac( bytes );
		// Short turns let other work onto the thread and let a new selection cancel a long decode.
		while ( !flac.IsFinished )
		{
			await GameTask.RunInThreadAsync( flac.DecodeSome );
			if ( !active() ) return null;
		}
		return await GameTask.RunInThreadAsync( () => RadioPcm.MakeSafeForSpeakers( flac.Mono, flac.Rate ) );
	}

	static async Task<RadioPcm> DecodeCompressed( RadioFormat format, byte[] bytes, Func<bool> active )
	{
		bool tooLong = await GameTask.RunInThreadAsync( () => format == RadioFormat.Mp3
			? RadioMp3.ExceedsFrameLimit( bytes )
			: RadioOgg.VorbisExceedsFrameLimit( bytes ) );
		if ( !active() ) return null;
		if ( tooLong ) return RadioPcm.Fail( "Too much decoded audio. Choose a shorter track or a lower sample rate." );

		// The engine caches clips by name, so the name comes from the content and not from the file.
		string clipName = $"overshoot-{Sandbox.Utility.Crc64.FromBytes( bytes ):x16}-{bytes.Length}";
		var options = new SoundFile.LoadOptions { Loop = false };
		if ( format == RadioFormat.Mp3 )
			return RadioMp3.StartsWithFrame( bytes )
				? await DecodeClip( SoundFile.FromMp3( clipName + ".mp3", bytes, options ), active )
				: RadioPcm.Fail( "Invalid MP3." );
		return RadioOgg.IdentifyCodec( bytes ) switch
		{
			OggCodec.Vorbis => await DecodeClip( SoundFile.FromOgg( clipName + ".ogg", bytes, options ), active ),
			OggCodec.Opus => await DecodeOpus( bytes, clipName, active ),
			OggCodec.Unsupported => RadioPcm.Fail( "Choose Ogg Vorbis or Opus." ),
			_ => RadioPcm.Fail( "Invalid Ogg stream." )
		};
	}

	static async Task<RadioPcm> DecodeClip( SoundFile clip, Func<bool> active )
	{
		if ( !clip.IsValid() || !RadioLimits.IsPlayableRate( clip.Rate ) ) return RadioPcm.Fail( "Invalid audio stream." );
		int rate = clip.Rate;
		var mono = await clip.GetSamplesAsync();
		if ( !active() ) return null;
		return await GameTask.RunInThreadAsync( () => RadioPcm.MakeSafeForSpeakers( mono, rate ) );
	}

	static async Task<RadioPcm> DecodeOpus( byte[] bytes, string clipName, Func<bool> active )
	{
		var stream = await GameTask.RunInThreadAsync( () => new RadioOpus( bytes ) );
		if ( !active() ) return null;
		var mono = await RadioOpusDecoder.Decode( stream, clipName, active );
		if ( !active() ) return null;
		return await GameTask.RunInThreadAsync( () => RadioPcm.MakeSafeForSpeakers( mono, RadioOpus.Rate ) );
	}
}
