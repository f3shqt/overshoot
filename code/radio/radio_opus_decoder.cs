using System.Threading.Tasks;

namespace Overshoot;

internal static class RadioOpusDecoder
{
	// The engine limits how much one call may decode.
	const int MaxBatchPackets = 12000, MaxBatchBytes = 14 * 1024 * 1024, MaxBatchFrames = 6000000;

	sealed record Batch( int FirstPacket, int WarmUpFrames, int Frames, List<ReadOnlyMemory<byte>> Packets )
	{
		internal int NewFrames => Frames - WarmUpFrames;
		internal int NextPacket => FirstPacket + Packets.Count;
	}

	internal static async Task<short[]> Decode( RadioOpus stream, string clipName, Func<bool> active )
	{
		var mono = new short[stream.EndFrame - stream.PreSkip];
		int nextPacket = 0, decodedFrames = 0;
		while ( nextPacket < stream.Packets.Count && decodedFrames < stream.EndFrame )
		{
			var batch = PlanBatch( stream, nextPacket );
			var clip = SoundFile.FromOpusPackets( $"{clipName}-{batch.FirstPacket}.opus", stream.Channels, batch.Packets );
			if ( !clip.IsValid() || clip.Rate != RadioOpus.Rate ) throw new MalformedAudioException();
			var samples = await clip.GetSamplesAsync();
			if ( !active() ) return null;
			if ( samples == null || samples.Length != batch.Frames ) throw new MalformedAudioException();

			int begin = Math.Max( decodedFrames, stream.PreSkip );
			int end = Math.Min( decodedFrames + batch.NewFrames, stream.EndFrame );
			if ( end > begin )
				Array.Copy( samples, begin - decodedFrames + batch.WarmUpFrames, mono, begin - stream.PreSkip, end - begin );
			decodedFrames += batch.NewFrames;
			nextPacket = batch.NextPacket;
		}
		if ( decodedFrames < stream.EndFrame ) throw new MalformedAudioException();
		if ( stream.Gain != 1 ) await GameTask.RunInThreadAsync( () => ApplyGain( mono, stream.Gain ) );
		return mono;
	}

	// Each batch repeats a little earlier audio, because a fresh Opus decoder needs time to settle.
	static Batch PlanBatch( RadioOpus stream, int nextPacket )
	{
		int first = nextPacket, warmUpFrames = 0;
		while ( first > 0 && warmUpFrames < RadioOpus.LongestPacketFrames ) warmUpFrames += stream.Packets[--first].Frames;

		int bytes = 0, frames = 0;
		var packets = new List<ReadOnlyMemory<byte>>();
		for ( int i = first; i < stream.Packets.Count && packets.Count < MaxBatchPackets; i++ )
		{
			var packet = stream.Packets[i];
			if ( bytes + packet.Data.Length > MaxBatchBytes || frames + packet.Frames > MaxBatchFrames ) break;
			packets.Add( packet.Data );
			bytes += packet.Data.Length;
			frames += packet.Frames;
		}
		if ( frames <= warmUpFrames ) throw new MalformedAudioException();
		return new( first, warmUpFrames, frames, packets );
	}

	static void ApplyGain( short[] mono, float gain )
	{
		for ( int i = 0; i < mono.Length; i++ )
			mono[i] = (short)Math.Clamp( mono[i] * gain, short.MinValue, short.MaxValue );
	}
}
