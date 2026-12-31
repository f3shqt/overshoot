namespace Overshoot;

internal sealed class RadioHost
{
	const int GroupLimit = 8, NoteLimit = 4;
	const double NoteSeconds = 20, PickCooldownSeconds = .25, SkipCooldownSeconds = .3;

	sealed class Group
	{
		internal RadioGroup State;
		internal RadioQueue Queue;
		internal RadioFrameGate Frames;
		internal double NextPickAt, NextSkipAt;
	}

	readonly Dictionary<int, RadioManifest> libraries = new();
	readonly List<Group> groups = new();
	readonly List<(RadioNote Note, double ExpiresAt)> notes = new();
	readonly Func<int, Vector3?> positionOf;
	readonly bool isPrivate;
	readonly Random random;
	int nextId = 1;

	internal int Version { get; private set; }
	internal List<RadioTrack> Tracks { get; private set; } = new();
	internal IReadOnlyDictionary<int, RadioManifest> Libraries => libraries;

	internal RadioHost( Func<int, Vector3?> positionOf, bool isPrivate = false, Random random = null )
	{
		this.positionOf = positionOf;
		this.isPrivate = isPrivate;
		this.random = random ?? new Random();
	}

	internal RadioState State => new(
		libraries.OrderBy( l => l.Key ).Select( l => new RadioShare( l.Key, l.Value.Revision ) ).ToArray(),
		groups.Select( g => g.State ).ToArray(),
		notes.Select( n => n.Note ).ToArray() );

	internal RadioGroup At( int cabinet ) => GroupAt( cabinet )?.State;

	Group GroupAt( int cabinet ) => groups.FirstOrDefault( g => g.State.Has( cabinet ) );

	bool Exists( int cabinet ) => positionOf( cabinet ) != null;

	internal void Clear()
	{
		libraries.Clear();
		groups.Clear();
		notes.Clear();
		Tracks = new();
		Version++;
	}

	internal void Publish( int slot, RadioManifest library, double now )
	{
		if ( libraries.TryGetValue( slot, out var previous ) && previous.Revision == library.Revision ) return;
		libraries[slot] = library;
		FollowLibraryChange( slot, now );
	}

	internal void Withdraw( int slot, double now )
	{
		if ( libraries.Remove( slot ) ) FollowLibraryChange( slot, now );
	}

	void FollowLibraryChange( int slot, double now )
	{
		Tracks = RadioTrack.Combine( libraries );
		Version++;
		foreach ( var group in groups.ToArray() )
		{
			group.State = group.State with { Multiple = Tracks.Count > 1 };
			if ( group.State.Slot == slot ) KeepOrReplaceTrack( group, now );
		}
	}

	void KeepOrReplaceTrack( Group group, double now )
	{
		string title = group.State.Title;
		int index = libraries.TryGetValue( group.State.Slot, out var library ) ? Array.IndexOf( library.Titles, title ) : -1;
		if ( index >= 0 ) group.State = group.State with { Revision = library.Revision, Index = index };
		else if ( isPrivate ) Advance( group, now, $"{title} is gone", "No tracks left" );
		else Advance( group, now, $"{title} is no longer shared", "No shared tracks left" );
	}

	internal string ControlOrRefuse( RadioRequest request, double now )
	{
		if ( !Exists( request.Cabinet ) ) return "Boombox unavailable";
		var group = GroupAt( request.Cabinet );
		if ( request.Action == RadioAction.Pick ) return PickOrRefuse( group, request, now );
		if ( request.Action == RadioAction.Link ) return LinkOrRefuse( group, request.Cabinet );
		if ( group == null ) return "This boombox is idle";
		switch ( request.Action )
		{
			case RadioAction.Unlink: return UnlinkOrRefuse( group, request.Cabinet );
			case RadioAction.Skip: return SkipOrRefuse( group, now );
			case RadioAction.Stop: Stop( group ); return null;
			case RadioAction.Pause: Pause( group ); return null;
			case RadioAction.Play: Resume( group, now ); return null;
			case RadioAction.ShuffleOn: SetShuffle( group, true ); return null;
			case RadioAction.ShuffleOff: SetShuffle( group, false ); return null;
			default: return "Boombox unavailable";
		}
	}

	string PickOrRefuse( Group group, RadioRequest request, double now )
	{
		var requested = request.Track;
		if ( !libraries.TryGetValue( requested.Slot, out var library ) || library.Revision != requested.Revision || !library.HasIndex( requested.Index ) )
			return "The list changed. Pick again.";
		if ( group == null )
		{
			if ( groups.Count >= GroupLimit ) return "Eight playlists are playing. Link to one or stop one first.";
			group = AddGroup( request.Cabinet, request.Shuffle, now );
		}
		else if ( group.NextPickAt > now ) return "Try again in a moment";
		group.NextPickAt = now + PickCooldownSeconds;
		var track = requested with { Title = library.Titles[requested.Index] };
		group.Queue.StartPass( track );
		group.State = group.State with { Paused = false };
		ForgetNotesAt( group.State.Cabinets );
		Begin( group, track, now, null );
		return null;
	}

	Group AddGroup( int cabinet, bool shuffle, double now )
	{
		var group = new Group
		{
			State = new( nextId++, new[] { cabinet }, 0, 0, 0, "", false, shuffle, Tracks.Count > 1, 0, 0, null ),
			Queue = new( shuffle, random ),
			Frames = new( now )
		};
		groups.Add( group );
		return group;
	}

	string LinkOrRefuse( Group group, int cabinet )
	{
		if ( group != null ) return "This boombox is already playing";
		if ( NearestWithRoom( groups, cabinet ) is not { } nearest )
			return groups.Count == 0 ? "Nothing is playing" : "This group has 32 speakers";
		AddSpeaker( nearest, cabinet );
		return null;
	}

	string UnlinkOrRefuse( Group group, int cabinet )
	{
		if ( group.State.Cabinets.Length < 2 ) return "This is the only speaker";
		Change( group, group.State with { Cabinets = group.State.Cabinets.Where( c => c != cabinet ).ToArray() } );
		return null;
	}

	string SkipOrRefuse( Group group, double now )
	{
		if ( !group.State.Multiple ) return "There is only one track";
		if ( group.NextSkipAt > now ) return "Try again in a moment";
		group.NextSkipAt = now + SkipCooldownSeconds;
		Advance( group, now, null, "Nothing else can play" );
		return null;
	}

	void Stop( Group group )
	{
		groups.Remove( group );
		Version++;
	}

	void Pause( Group group )
	{
		if ( !group.State.Paused ) Change( group, group.State with { Paused = true } );
	}

	void Resume( Group group, double now )
	{
		if ( group.State.Paused ) RestartFrames( group, group.State with { Paused = false }, now );
	}

	void SetShuffle( Group group, bool shuffle )
	{
		if ( shuffle == group.State.Shuffle ) return;
		group.Queue.SetShuffle( shuffle, group.State.Track );
		Change( group, group.State with { Shuffle = shuffle } );
	}

	void Change( Group group, RadioGroup state )
	{
		group.State = state;
		Version++;
	}

	void RestartFrames( Group group, RadioGroup state, double now )
	{
		Change( group, state with { Epoch = state.Epoch + 1 } );
		group.Frames.RestartSequence( now );
	}

	void Begin( Group group, RadioTrack track, double now, string note )
	{
		var state = group.State with
		{
			Slot = track.Slot, Revision = track.Revision, Index = track.Index, Title = track.Title, Take = group.State.Take + 1, Note = note
		};
		RestartFrames( group, state, now );
	}

	void Advance( Group group, double now, string noteOnNext, string noteAtEnd )
	{
		if ( group.Queue.Next( Tracks, group.State.Track ) is { } next ) Begin( group, next, now, noteOnNext );
		else End( group, noteAtEnd, now );
	}

	void End( Group group, string text, double now )
	{
		Stop( group );
		if ( notes.Count >= NoteLimit ) notes.RemoveAt( 0 );
		notes.Add( (new( group.State.Cabinets, text ), now + NoteSeconds) );
	}

	void ForgetNotesAt( int[] cabinets ) => notes.RemoveAll( n => n.Note.Cabinets.Intersect( cabinets ).Any() );

	void SkipUnplayable( Group group, double now )
	{
		group.Queue.Reject( group.State.Track );
		Advance( group, now, $"Skipped {group.State.Title}", "None of the tracks could play" );
	}

	Group GroupPlayedBy( int slot, int id, int epoch ) =>
		groups.FirstOrDefault( g => g.State.Id == id ) is { } group && group.State.Slot == slot && group.State.Epoch == epoch ? group : null;

	internal void ReportEnd( int slot, int id, int epoch, bool failed, double now )
	{
		if ( GroupPlayedBy( slot, id, epoch ) is not { } group ) return;
		bool endedAtOnce = !isPrivate && group.Frames.PlayedTooLittle;
		if ( failed || endedAtOnce ) SkipUnplayable( group, now );
		else Advance( group, now, null, "Nothing else can play" );
	}

	internal bool TryAdmitFrame( int slot, int id, int epoch, int sequence, byte[] block, double now ) =>
		RadioFrameGate.IsWellFormed( sequence, block )
			&& GroupPlayedBy( slot, id, epoch ) is { State.Paused: false } group
			&& group.Frames.TryAdmit( sequence, now );

	internal void Tick( double now )
	{
		if ( notes.RemoveAll( n => n.ExpiresAt < now ) > 0 ) Version++;
		foreach ( var group in groups.ToArray() )
		{
			DropMissingCabinets( group );
			bool expectsFrames = !isPrivate && group.State.Cabinets.Length > 0 && !group.State.Paused;
			if ( expectsFrames && group.Frames.HasTimedOut( now ) ) SkipUnplayable( group, now );
		}
	}

	void DropMissingCabinets( Group group )
	{
		if ( group.State.Cabinets.All( Exists ) ) return;
		Change( group, group.State with { Cabinets = group.State.Cabinets.Where( Exists ).ToArray() } );
		if ( group.State.Cabinets.Length == 0 ) groups.Remove( group );
	}

	internal void JoinNearestPlaying( int cabinet )
	{
		if ( !Exists( cabinet ) || GroupAt( cabinet ) != null ) return;
		if ( NearestWithRoom( groups.Where( g => !g.State.Paused ), cabinet ) is { } group ) AddSpeaker( group, cabinet );
	}

	internal void Cover( int cabinet, int[] otherCabinets )
	{
		if ( GroupAt( cabinet ) is not { } group ) return;
		foreach ( int other in otherCabinets )
			if ( group.State.HasRoom && GroupAt( other ) == null && Exists( other ) ) AddSpeaker( group, other );
	}

	void AddSpeaker( Group group, int cabinet )
	{
		Change( group, group.State with { Cabinets = group.State.Cabinets.Append( cabinet ).ToArray() } );
		ForgetNotesAt( new[] { cabinet } );
	}

	Group NearestWithRoom( IEnumerable<Group> candidates, int cabinet )
	{
		var nearest = NearestWithRoom( candidates.Select( g => g.State ), cabinet, positionOf ).Group;
		return nearest == null ? null : groups.First( g => g.State.Id == nearest.Id );
	}

	internal static float DistanceSquaredToPlaying( IEnumerable<RadioGroup> groups, int cabinet, Func<int, Vector3?> positionOf ) =>
		NearestWithRoom( groups.Where( g => !g.Paused ), cabinet, positionOf ).DistanceSquared;

	static (RadioGroup Group, float DistanceSquared) NearestWithRoom( IEnumerable<RadioGroup> groups, int cabinet, Func<int, Vector3?> positionOf )
	{
		RadioGroup nearest = null;
		float shortest = float.MaxValue;
		if ( positionOf( cabinet ) is not { } position ) return (null, shortest);
		foreach ( var group in groups.Where( g => g.HasRoom ) )
			foreach ( int speaker in group.Cabinets )
			{
				if ( positionOf( speaker ) is not { } speakerPosition ) continue;
				float distanceSquared = (speakerPosition - position).LengthSquared;
				if ( distanceSquared >= shortest ) continue;
				shortest = distanceSquared;
				nearest = group;
			}
		return (nearest, shortest);
	}
}
