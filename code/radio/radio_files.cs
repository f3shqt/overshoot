using System.Threading.Tasks;

namespace Overshoot;

// Only the player who owns a track opens its file. All names are local folder
// entries from that player's own list. Receivers never invoke this class.
internal static class RadioFiles
{
	internal static async Task<RadioPcm> Load( string folder, string file, Func<bool> active )
	{
		try
		{
			if ( !RadioLimits.Listed( file ) || file.StartsWith( "." ) || file.Contains( '/' ) ||
				file.Contains( '\\' ) || file.Contains( ':' ) ) return RadioPcm.Fail( "Unsupported file." );
			string path = $"{folder}/{file}";
			var fs = FileSystem.Data;
			if ( !fs.FileExists( path ) ) return RadioPcm.Fail( "File missing. Refresh the list." );
			if ( RadioLimits.SizeProblem( path, fs.FileSize( path ) ) is { } size ) return RadioPcm.Fail( size );
			var bytes = await fs.ReadAllBytesAsync( path );
			if ( !active() ) return null;
			if ( RadioLimits.SizeProblem( file, bytes?.Length ?? 0 ) is { } changed ) return RadioPcm.Fail( changed );
			var reader = await GameTask.RunInThreadAsync( () => RadioReader.Open( RadioLimits.Extension( file ), bytes ) );
			if ( !active() ) return null;
			if ( reader != null )
			{
				// Release the worker between batches and let Stop or a new selection cancel
				// an in-flight decode without finishing the rest of the file.
				short[] samples;
				do
				{
					samples = await GameTask.RunInThreadAsync( reader.ReadChunk );
					if ( !active() ) return null;
				} while ( samples == null );
				return await GameTask.RunInThreadAsync( () => RadioPcm.Check( samples, reader.Rate ) );
			}
			if ( RadioLimits.MaybeLossless( file ) )
				return await GameTask.RunInThreadAsync( () => DecodePcm( file, bytes ) );

			string error = await GameTask.RunInThreadAsync( () => RadioLimits.Problem( file, bytes ) );
			if ( !active() ) return null;
			if ( error != null ) return RadioPcm.Fail( error );
			// Key cached engine clips by content, never by a user's filename.
			var key = $"overshoot-{Sandbox.Utility.Crc64.FromBytes( bytes ):x16}-{bytes.Length}";
			var options = new SoundFile.LoadOptions { Loop = false };
			SoundFile clip;
			if ( RadioLimits.Extension( file ) == "mp3" )
			{
				if ( !MpegHeader( bytes ) ) return RadioPcm.Fail( "Invalid MP3." );
				clip = SoundFile.FromMp3( key + ".mp3", bytes, options );
			}
			else
			{
				if ( bytes.Length < 28 || !Match( bytes, 0, "OggS" ) || bytes[4] != 0 )
					return RadioPcm.Fail( "Invalid Ogg stream." );
				int header = 27 + bytes[26];
				if ( Match( bytes, header, "OpusHead" ) )
				{
					var opus = await GameTask.RunInThreadAsync( () => RadioOpus.Parse( bytes ) );
					if ( !active() ) return null;
					var pcm = await DecodeOpus( opus, key, active );
					if ( !active() ) return null;
					return await GameTask.RunInThreadAsync( () => RadioPcm.Check( pcm, 48000 ) );
				}
				if ( header >= bytes.Length || bytes[header] != 1 || !Match( bytes, header + 1, "vorbis" ) )
					return RadioPcm.Fail( "Choose Ogg Vorbis or Opus." );
				clip = SoundFile.FromOgg( key + ".ogg", bytes, options );
			}
			if ( !clip.IsValid() || clip.Rate is < 8000 or > 192000 ) return RadioPcm.Fail( "Invalid audio stream." );
			int rate = clip.Rate;
			var mono = await clip.GetSamplesAsync();
			if ( !active() ) return null;
			return await GameTask.RunInThreadAsync( () => RadioPcm.Check( mono, rate ) );
		}
		catch ( Exception )
		{
			return RadioPcm.Fail( "Couldn’t decode this file." );
		}
	}

	static bool Match( byte[] data, int at, string tag )
	{
		if ( at < 0 || at > data.Length - tag.Length ) return false;
		for ( int i = 0; i < tag.Length; i++ )
			if ( data[at + i] != tag[i] ) return false;
		return true;
	}

	static bool MpegHeader( byte[] bytes )
	{
		int at = 0;
		while ( at <= bytes.Length - 10 && Match( bytes, at, "ID3" ) )
		{
			int tag = 0;
			for ( int i = 6; i < 10; i++ )
			{
				if ( bytes[at + i] > 127 ) return false;
				tag = (tag << 7) | bytes[at + i];
			}
			int footer = bytes[at + 3] == 4 && (bytes[at + 5] & 16) != 0 ? 10 : 0;
			at += tag + 10 + footer;
		}
		// Permit a small zero pad after a tag. Require a Layer III frame.
		while ( at < bytes.Length && bytes[at] == 0 ) at++;
		return at <= bytes.Length - 4 && bytes[at] == 255 && (bytes[at + 1] & 0xe6) == 0xe2 &&
			(bytes[at + 1] & 0x18) != 8 && (bytes[at + 2] & 12) != 12 && (bytes[at + 2] >> 4) is > 0 and < 15;
	}

	static RadioPcm DecodePcm( string file, byte[] bytes )
	{
		if ( RadioLimits.Problem( file, bytes ) is { } error ) return RadioPcm.Fail( error );
		int rate;
		var mono = RadioLimits.Extension( file ) switch
		{
			"wav" or "wave" => RadioWave.Decode( bytes, out rate ),
			_ => RadioAiff.Decode( bytes, out rate )
		};
		return RadioPcm.Check( mono, rate );
	}

	// Each engine Opus call has its own byte, frame and packet limits. Bound
	// every batch and prime the next decoder with 120 ms of overlapping audio.
	// Discard the overlap, encoder delay and final padding at sample precision.
	static async Task<short[]> DecodeOpus( RadioOpus opus, string key, Func<bool> active )
	{
		var mono = new short[opus.EndFrame - opus.PreSkip];
		int index = 0, timeline = 0;
		while ( index < opus.Packets.Count && timeline < opus.EndFrame )
		{
			int first = index, overlap = 0;
			while ( first > 0 && overlap < 5760 ) overlap += opus.Samples[--first];
			int bytes = 0, frames = 0;
			var batch = new List<ReadOnlyMemory<byte>>();
			for ( int i = first; i < opus.Packets.Count && batch.Count < 12000; ++i )
			{
				if ( bytes + opus.Packets[i].Length > 14 * 1024 * 1024 ||
					frames + opus.Samples[i] > 6000000 ) break;
				batch.Add( opus.Packets[i] );
				bytes += opus.Packets[i].Length;
				frames += opus.Samples[i];
			}
			if ( frames <= overlap ) throw new InvalidOperationException();
			var file = SoundFile.FromOpusPackets( $"{key}-{first}.opus", opus.Channels, batch );
			if ( !file.IsValid() || file.Rate != 48000 ) throw new InvalidOperationException();
			var partial = await file.GetSamplesAsync();
			if ( !active() ) return null;
			if ( partial == null || partial.Length != frames ) throw new InvalidOperationException();
			int begin = Math.Max( timeline, opus.PreSkip );
			int end = Math.Min( timeline + frames - overlap, opus.EndFrame );
			if ( end > begin ) Array.Copy( partial, begin - timeline + overlap, mono, begin - opus.PreSkip, end - begin );
			timeline += frames - overlap;
			index = first + batch.Count;
		}
		if ( timeline < opus.EndFrame ) throw new InvalidOperationException();
		if ( opus.Gain != 1 )
			await GameTask.RunInThreadAsync( () =>
			{
				for ( int i = 0; i < mono.Length; i++ )
					mono[i] = (short)Math.Clamp( mono[i] * opus.Gain, short.MinValue, short.MaxValue );
			} );
		return mono;
	}
}
