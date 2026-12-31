using System.Threading.Tasks;

namespace Overshoot;

internal sealed class RadioDeck
{
	const double SpeakerDrainSeconds = .35, MaxPacketDelaySeconds = .20;
	const double ReportAtOnce = 0;
	const int MaxWritesPerUpdate = 12, MinQueuedSamples = 2048, QueuesPerSecond = 6;

	readonly Radio radio;
	readonly bool isPrivate;
	RadioPcm track;
	RadioAudio encoder;
	RadioSpeaker receiver;
	RadioOutput privateOutput;
	string file;
	int openedTake, startedEpoch, latestLoad, cursor, sequence, reportedEpoch;
	bool failed, ended, silent;
	double nextPacketAt, reportEndAfter;

	internal RadioGroup State { get; private set; }
	internal bool Loading { get; private set; }

	bool BelongsToThisPlayer => isPrivate || State.Slot == radio.Slot && radio.Sharing;
	bool IsOpen => openedTake == State.Take;

	internal RadioDeck( Radio radio, bool isPrivate )
	{
		this.radio = radio;
		this.isPrivate = isPrivate;
	}

	internal void Apply( RadioGroup next )
	{
		if ( State == null || State.Epoch != next.Epoch || State.Paused != next.Paused )
		{
			receiver?.Stop();
			nextPacketAt = RealTime.NowDouble;
		}
		State = next;
		if ( startedEpoch == next.Epoch ) return;
		startedEpoch = next.Epoch;
		sequence = 0;
	}

	internal void Clear()
	{
		Unload();
		receiver?.Stop();
		State = null;
	}

	void Unload()
	{
		StopTrack();
		openedTake = 0;
		file = null;
		track = null;
	}

	void StopTrack()
	{
		latestLoad++;
		Loading = failed = ended = false;
		encoder = null;
		privateOutput?.Stop();
		privateOutput = null;
	}

	void Open()
	{
		// While this player's own library is being replaced, the host still names the old one for a moment.
		if ( radio.FileOrNull( isPrivate, State ) is not { } name ) return;
		StopTrack();
		openedTake = State.Take;
		cursor = reportedEpoch = 0;
		bool alreadyLoaded = name == file && track != null;
		if ( alreadyLoaded )
		{
			StartTrack();
			return;
		}
		track = null;
		file = name;
		Loading = true;
		_ = Load( name, latestLoad );
	}

	async Task Load( string name, int load )
	{
		bool IsWanted() => load == latestLoad && radio.IsValid() && State != null;
		RadioPcm loaded = null;
		try { loaded = await RadioFiles.Load( Radio.MusicFolder, name, IsWanted ); }
		catch ( Exception ) { }
		if ( !IsWanted() ) return;
		Loading = false;
		if ( ProblemWith( loaded ) is { } problem )
		{
			file = null;
			failed = true;
			radio.ShowMessage( $"{problem} {State.Title}" );
		}
		else
		{
			track = loaded;
			StartTrack();
		}
		radio.MarkChanged();
	}

	static string ProblemWith( RadioPcm loaded )
	{
		if ( loaded == null ) return "Couldn’t open that track.";
		if ( loaded.Error != null ) return loaded.Error;
		return loaded.Mono.Length < loaded.Rate / 2 ? "That track is too short." : null;
	}

	void StartTrack()
	{
		encoder = isPrivate ? null : new RadioAudio( track.Mono, track.Rate );
		nextPacketAt = RealTime.NowDouble;
	}

	internal void Receive( int epoch, int sequence, byte[] block )
	{
		if ( State == null || State.Epoch != epoch || State.Paused || silent ) return;
		(receiver ??= new()).Accept( sequence, block );
	}

	internal void Update( List<Vector3> speakers, float gain )
	{
		if ( State == null ) return;
		silent = speakers.Count == 0 || gain <= 0;
		if ( BelongsToThisPlayer ) PlayTrack( speakers, gain );
		else if ( openedTake != 0 ) Unload();
		if ( isPrivate || State.Paused ) return;
		if ( silent ) receiver?.Stop();
		else receiver?.Update( speakers, gain );
	}

	void PlayTrack( List<Vector3> speakers, float gain )
	{
		if ( !IsOpen ) Open();
		if ( !IsOpen ) return;
		bool playable = track != null && !ended && !failed;
		if ( playable && isPrivate && speakers.Count > 0 ) PlayPrivately( speakers, gain );
		else if ( playable && !isPrivate && !State.Paused ) Broadcast();
		ReportEndOncePerEpoch();
	}

	void ReportEndOncePerEpoch()
	{
		bool finished = failed || ended && RealTime.NowDouble > reportEndAfter;
		if ( !finished || reportedEpoch == State.Epoch ) return;
		reportedEpoch = State.Epoch;
		radio.ReportEnd( isPrivate, State, failed );
	}

	void Broadcast()
	{
		double now = RealTime.NowDouble;
		if ( nextPacketAt < now - MaxPacketDelaySeconds ) nextPacketAt = now;
		while ( nextPacketAt <= now )
		{
			if ( encoder.Ended )
			{
				End( now + SpeakerDrainSeconds );
				return;
			}
			nextPacketAt += RadioAudio.Period;
			var block = encoder.Next( !State.Multiple );
			Receive( State.Epoch, ++sequence, block );
			radio.Send( State.Id, State.Epoch, sequence, block );
		}
	}

	void End( double reportAfter )
	{
		ended = true;
		reportEndAfter = reportAfter;
	}

	void PlayPrivately( List<Vector3> speakers, float gain )
	{
		privateOutput ??= new RadioOutput( track.Rate );
		privateOutput.MatchSpeakerCount( speakers.Count );
		if ( privateOutput.Closed && !State.Paused && !privateOutput.IsPlaying )
		{
			End( ReportAtOnce );
			return;
		}
		QueueSamples();
		if ( !privateOutput.TryPlayAt( speakers, gain, State.Paused ) ) radio.StopUnavailableSpeaker( State );
	}

	void QueueSamples()
	{
		for ( int writes = 0; !privateOutput.Closed && writes < MaxWritesPerUpdate; writes++ )
		{
			int missing = Math.Max( MinQueuedSamples, track.Rate / QueuesPerSecond ) - privateOutput.Stream.QueuedSampleCount;
			int count = Math.Min( Math.Min( privateOutput.Stream.MaxWriteSampleCount, missing ), track.Mono.Length - cursor );
			if ( count <= 0 ) return;
			privateOutput.Write( track.Mono.AsSpan( cursor, count ) );
			cursor += count;
			if ( cursor < track.Mono.Length ) continue;
			if ( State.Multiple ) privateOutput.Finish();
			else cursor = 0;
		}
	}
}
