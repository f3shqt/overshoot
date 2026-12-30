using System.Threading.Tasks;

namespace Overshoot;

/// <summary>One group on this machine. It listens, and when the track is ours it also reads and sends it.
/// Linked cabinets receive the exact same samples in the same update, never another network broadcast.</summary>
internal sealed class RadioDeck
{
	const double Drain = .35;
	readonly Radio owner;
	readonly bool local;
	internal RadioGroup State { get; private set; }
	internal bool Synced;
	internal readonly List<Vector3> Points = new();
	internal bool Loading { get; private set; }

	RadioPcm track;
	RadioAudio source;
	RadioSpeaker receiver;
	RadioOutput solo;
	SoundHandle wave => solo?.Handle;
	string file;
	int take, epoch, request, cursor, sequence, reported;
	bool failed, ended, silent;
	double nextPacket, endedAt;

	internal RadioDeck( Radio owner, bool local )
	{
		this.owner = owner;
		this.local = local;
	}

	bool Ours => local || State.Slot == owner.Slot && owner.Sharing;

	internal void Apply( RadioGroup next )
	{
		var before = State;
		State = next;
		if ( before == null || before.Epoch != next.Epoch || before.Paused != next.Paused )
		{
			receiver?.Stop();
			nextPacket = RealTime.NowDouble;
		}
		if ( epoch == next.Epoch ) return;
		epoch = next.Epoch;
		sequence = 0;
	}

	void Unload()
	{
		request++;
		take = 0;
		file = null;
		track = null;
		source = null;
		Loading = failed = ended = false;
		solo?.Stop();
		solo = null;
	}

	internal void Clear()
	{
		Unload();
		receiver?.Stop();
		State = null;
	}

	/// <summary>Open the chosen track, unless it is the one already in memory.</summary>
	void Open()
	{
		// While our own list is being replaced the host still names the old one. It catches up in a moment.
		if ( !owner.Resolve( local, State, out var name ) ) return;
		request++;
		take = State.Take;
		cursor = reported = 0;
		failed = ended = Loading = false;
		source = null;
		solo?.Stop();
		solo = null;
		if ( name == file && track != null ) { Ready(); return; }
		track = null;
		file = name;
		Loading = true;
		_ = Load( name, request );
	}

	async Task Load( string name, int ticket )
	{
		bool Active() => ticket == request && owner.IsValid() && State != null;
		string error = "Couldn’t open that track.";
		try
		{
			var audio = await RadioFiles.Load( Radio.MusicFolder, name, Active );
			if ( !Active() || audio == null ) return;
			error = audio.Error ?? (audio.Mono.Length < audio.Rate / 2 ? "That track is too short." : null);
			if ( error == null )
			{
				track = audio;
				Ready();
			}
		}
		catch ( Exception ) { }
		finally
		{
			if ( Active() )
			{
				Loading = false;
				if ( error != null )
				{
					file = null;
					failed = true;
					owner.Say( $"{error} {State.Title}" );
				}
				owner.Touch();
			}
		}
	}

	void Ready()
	{
		source = local ? null : new RadioAudio( track.Mono, track.Rate );
		nextPacket = RealTime.NowDouble;
	}

	internal void Receive( int epoch, int number, byte[] frame )
	{
		if ( State == null || State.Epoch != epoch || State.Paused || silent ) return;
		(receiver ??= new()).Accept( number, frame );
	}

	/// <summary>No points means that this player should not hear the group at all.</summary>
	internal void Update( float gain )
	{
		if ( State == null ) return;
		silent = Points.Count == 0 || gain <= 0;
		if ( !Ours ) { if ( take != 0 ) Unload(); }
		else
		{
			if ( take != State.Take ) Open();
			bool ready = take == State.Take && track != null && !ended && !failed;
			if ( ready && local && Points.Count > 0 ) PlayLocal( gain );
			else if ( ready && !local && !State.Paused ) Broadcast();
			// Tell the host once per epoch. It ignores reports that crossed with a new one.
			if ( take == State.Take && (failed || ended && RealTime.NowDouble > endedAt + Drain) && reported != State.Epoch )
			{
				reported = State.Epoch;
				owner.Report( local, State, failed );
			}
		}
		if ( local || State.Paused ) return;
		if ( silent ) receiver?.Stop();
		else receiver?.Update( Points, gain );
	}

	void Broadcast()
	{
		double now = RealTime.NowDouble;
		if ( nextPacket < now - .20 ) nextPacket = now;
		while ( nextPacket <= now )
		{
			if ( source.Ended )
			{
				// Let the last blocks leave the speakers before the host moves on.
				ended = true;
				endedAt = now;
				break;
			}
			nextPacket += RadioAudio.Period;
			var data = source.Next( !State.Multiple );
			Receive( State.Epoch, ++sequence, data );
			owner.Send( State.Id, State.Epoch, sequence, data );
		}
	}

	void PlayLocal( float gain )
	{
		solo ??= new RadioOutput( track.Rate );
		solo.Match( Points.Count );
		if ( solo.Closed && !State.Paused && (!wave.IsValid() || wave.IsStopped || !wave.IsPlaying) )
		{
			ended = true;
			endedAt = 0;
			return;
		}
		for ( int writes = 0; !solo.Closed && writes < 12; ++writes )
		{
			int needed = Math.Max( 2048, track.Rate / 6 ) - solo.Stream.QueuedSampleCount;
			int count = Math.Min( Math.Min( solo.Stream.MaxWriteSampleCount, needed ), track.Mono.Length - cursor );
			if ( count <= 0 ) break;
			solo.Write( track.Mono.AsSpan( cursor, count ) );
			cursor += count;
			if ( cursor == track.Mono.Length )
			{
				if ( !State.Multiple ) cursor = 0;
				else solo.Finish();
			}
		}
		if ( !solo.Place( Points, gain, State.Paused ) ) owner.Silence( State );
	}
}
