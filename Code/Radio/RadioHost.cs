namespace Overshoot;

internal enum RadioAction : byte { Pick, Play, Pause, Skip, ShuffleOn, ShuffleOff, Stop, Link, Unlink }

/// <summary>What everybody knows about one group of linked cabinets. The epoch changes whenever frames have
/// to start again, the take only when a track starts from its beginning.</summary>
internal sealed record RadioGroup( int Id, int[] Cabinets, int Slot, int Revision, int Index, string Title,
	bool Paused, bool Shuffle, bool Multiple, int Epoch, int Take, string Note )
{
	internal RadioTrack Track => new( Slot, Revision, Index, Title );
	internal bool Has( int cabinet ) => Array.IndexOf( Cabinets, cabinet ) >= 0;
}
internal sealed record RadioShare( int Slot, int Revision );
/// <summary>Why the music stopped at these cabinets.</summary>
internal sealed record RadioNote( int[] Cabinets, string Text );
internal sealed record RadioState( RadioShare[] Shares, RadioGroup[] Groups, RadioNote[] Notes )
{
	internal static readonly RadioState Empty = new( Array.Empty<RadioShare>(), Array.Empty<RadioGroup>(), Array.Empty<RadioNote>() );
}

/// <summary>Decides what every group plays. The host runs one for the lobby. Each machine also runs a private
/// one for tracks only its own player hears. It touches neither the scene, the network nor any file.</summary>
internal sealed class RadioHost
{
	internal const int GroupLimit = 8, SpeakerLimit = 32;
	// Decoding a long file takes a while. Silence in the middle of a track does not.
	internal const double LoadLimit = 25, StallLimit = 15;
	const int ShortFrames = 10, NoteLimit = 4;
	const double NoteTime = 20;

	sealed class Group
	{
		internal RadioGroup State;
		internal RadioQueue Queue;
		internal double LastAudio, BudgetTime, NextPick, NextSkip;
		internal float Budget = 6;
		internal int Frames, High;
		internal uint Recent;
	}

	readonly Dictionary<int, RadioManifest> libraries = new();
	readonly List<Group> groups = new();
	readonly List<(RadioNote Note, double Until)> notes = new();
	readonly Func<int, Vector3?> where;
	readonly bool local;
	readonly Random random;
	int nextId = 1;

	/// <summary>Changes with every change of the state.</summary>
	internal int Version { get; private set; }
	/// <summary>Everything that can play, in the order it is listed.</summary>
	internal List<RadioTrack> Tracks { get; private set; } = new();
	internal IReadOnlyDictionary<int, RadioManifest> Libraries => libraries;

	/// <param name="where">Position of a boombox, or null once it is gone.</param>
	/// <param name="local">Played directly from memory, so there are no frames to wait for.</param>
	internal RadioHost( Func<int, Vector3?> where, bool local = false, Random random = null )
	{
		this.where = where;
		this.local = local;
		this.random = random ?? new Random();
	}

	internal RadioState State => new( libraries.OrderBy( l => l.Key ).Select( l => new RadioShare( l.Key, l.Value.Revision ) ).ToArray(),
		groups.Select( g => g.State ).ToArray(), notes.Select( n => n.Note ).ToArray() );

	internal RadioGroup At( int cabinet ) => Holding( cabinet )?.State;
	Group Holding( int cabinet ) => groups.FirstOrDefault( g => g.State.Has( cabinet ) );

	internal void Clear()
	{
		libraries.Clear();
		groups.Clear();
		notes.Clear();
		Tracks = new();
		Version++;
	}

	/// <summary>A new, changed or (null) withdrawn library.</summary>
	internal void Publish( int slot, RadioManifest list, double now )
	{
		if ( list == null ? !libraries.Remove( slot ) : libraries.TryGetValue( slot, out var old ) && old.Revision == list.Revision ) return;
		if ( list != null ) libraries[slot] = list;
		Tracks = RadioTrack.Combine( libraries );
		Version++;
		foreach ( var group in groups.ToArray() )
		{
			var state = group.State = group.State with { Multiple = Tracks.Count > 1 };
			if ( state.Slot != slot ) continue;
			int index = list == null ? -1 : Array.IndexOf( list.Titles, state.Title );
			// The owner already has this one in memory. Only its number changed.
			if ( index >= 0 ) group.State = state with { Revision = list.Revision, Index = index };
			else if ( local ) Advance( group, now, $"{state.Title} is gone", "No tracks left" );
			else Advance( group, now, $"{state.Title} is no longer shared", "No shared tracks left" );
		}
	}

	/// <summary>Null when it worked, otherwise a few words for the player.</summary>
	internal string Control( RadioAction action, int cabinet, RadioTrack track, bool shuffle, double now )
	{
		if ( where( cabinet ) == null ) return "Boombox unavailable";
		var group = Holding( cabinet );
		if ( action == RadioAction.Pick )
		{
			if ( !libraries.TryGetValue( track.Slot, out var list ) || list.Revision != track.Revision || (uint)track.Index >= (uint)list.Titles.Length )
				return "The list changed. Pick again.";
			// Never trust a title from a request.
			track = track with { Title = list.Titles[track.Index] };
			if ( group == null )
			{
				if ( groups.Count >= GroupLimit ) return "Eight playlists are playing. Link to one or stop one first.";
				group = new Group { Queue = new( shuffle, random ), BudgetTime = now };
				group.State = new( nextId++, new[] { cabinet }, 0, 0, 0, "", false, shuffle, Tracks.Count > 1, 0, 0, null );
				groups.Add( group );
			}
			else if ( group.NextPick > now ) return "Try again in a moment";
			group.NextPick = now + .25;
			group.Queue.Start( track );
			group.State = group.State with { Paused = false };
			notes.RemoveAll( n => n.Note.Cabinets.Any( group.State.Has ) );
			Begin( group, track, now, null );
			return null;
		}
		if ( action == RadioAction.Link )
		{
			if ( group != null ) return "This boombox is already playing";
			var nearest = Nearest( cabinet, false );
			if ( nearest == null ) return groups.Count == 0 ? "Nothing is playing" : "This group has 32 speakers";
			Add( nearest, cabinet );
			return null;
		}
		if ( group == null ) return "This boombox is idle";
		var state = group.State;
		switch ( action )
		{
			case RadioAction.Unlink:
				if ( state.Cabinets.Length < 2 ) return "This is the only speaker";
				group.State = state with { Cabinets = state.Cabinets.Where( c => c != cabinet ).ToArray() };
				break;
			case RadioAction.Stop:
				groups.Remove( group );
				break;
			case RadioAction.Pause:
				if ( state.Paused ) return null;
				group.State = state with { Paused = true };
				break;
			case RadioAction.Play:
				if ( !state.Paused ) return null;
				group.State = state with { Paused = false };
				Restart( group, now );
				break;
			case RadioAction.Skip:
				if ( !state.Multiple ) return "There is only one track";
				if ( group.NextSkip > now ) return "Try again in a moment";
				group.NextSkip = now + .3;
				Advance( group, now, null, "Nothing else can play" );
				break;
			case RadioAction.ShuffleOn:
			case RadioAction.ShuffleOff:
				bool on = action == RadioAction.ShuffleOn;
				if ( on == state.Shuffle ) return null;
				group.Queue.SetShuffle( on, state.Track );
				group.State = state with { Shuffle = on };
				break;
			default: return "Boombox unavailable";
		}
		Version++;
		return null;
	}

	/// <summary>Frames start again with a clean sequence. The rate budget carries on.</summary>
	void Restart( Group group, double now )
	{
		group.State = group.State with { Epoch = group.State.Epoch + 1 };
		group.LastAudio = now;
		group.Frames = group.High = 0;
		group.Recent = 0;
		Version++;
	}

	void Begin( Group group, RadioTrack track, double now, string note )
	{
		group.State = group.State with
		{
			Slot = track.Slot, Revision = track.Revision, Index = track.Index, Title = track.Title, Take = group.State.Take + 1, Note = note
		};
		Restart( group, now );
	}

	void Advance( Group group, double now, string note, string end )
	{
		if ( group.Queue.Next( Tracks, group.State.Track ) is { } next ) Begin( group, next, now, note );
		else End( group, end, now );
	}

	void End( Group group, string text, double now )
	{
		groups.Remove( group );
		if ( notes.Count >= NoteLimit ) notes.RemoveAt( 0 );
		notes.Add( (new( group.State.Cabinets, text ), now + NoteTime) );
		Version++;
	}

	void Reject( Group group, double now )
	{
		group.Queue.Reject( group.State.Track );
		Advance( group, now, $"Skipped {group.State.Title}", "None of the tracks could play" );
	}

	Group From( int slot, int id, int epoch )
	{
		var group = groups.FirstOrDefault( g => g.State.Id == id );
		return group != null && group.State.Slot == slot && group.State.Epoch == epoch ? group : null;
	}

	/// <summary>The player whose track it is reached the end of it.</summary>
	internal void Finished( int slot, int id, int epoch, double now )
	{
		if ( From( slot, id, epoch ) is not { } group ) return;
		// Something that ends at once is as good as unreadable, and must not spin through the list.
		if ( !local && group.Frames < ShortFrames ) Reject( group, now );
		else Advance( group, now, null, "Nothing else can play" );
	}

	/// <summary>The player whose track it is cannot read it.</summary>
	internal void Failed( int slot, int id, int epoch, double now )
	{
		if ( From( slot, id, epoch ) is { } group ) Reject( group, now );
	}

	/// <summary>Should this frame go out? Reordered blocks are allowed, duplicates are not.</summary>
	internal bool Frame( int slot, int id, int epoch, int sequence, byte[] block, double now )
	{
		if ( sequence is < 1 or > 1000000000 || !RadioAudio.Valid( block ) || From( slot, id, epoch ) is not { } group || group.State.Paused ) return false;
		int gap = sequence - group.High;
		if ( gap < -10 || gap <= 0 && (group.Recent & (1u << -gap)) != 0 ) return false;
		group.Budget = Math.Min( 6, group.Budget + (float)((now - group.BudgetTime) * 24) );
		group.BudgetTime = now;
		if ( group.Budget < 1 ) return false;
		group.Budget--;
		group.LastAudio = now;
		group.Frames++;
		if ( gap > 0 )
		{
			group.Recent = gap > 10 ? 1u : (group.Recent << gap) | 1u;
			group.High = sequence;
		}
		else group.Recent |= 1u << -gap;
		return true;
	}

	/// <summary>Drop cabinets that were removed and tracks whose owner went quiet.</summary>
	internal void Tick( double now )
	{
		if ( notes.RemoveAll( n => n.Until < now ) > 0 ) Version++;
		foreach ( var group in groups.ToArray() )
		{
			if ( group.State.Cabinets.Any( c => where( c ) == null ) )
			{
				group.State = group.State with { Cabinets = group.State.Cabinets.Where( c => where( c ) != null ).ToArray() };
				if ( group.State.Cabinets.Length == 0 ) groups.Remove( group );
				Version++;
			}
			if ( !local && group.State.Cabinets.Length > 0 && !group.State.Paused &&
				now - group.LastAudio > (group.Frames == 0 ? LoadLimit : StallLimit) ) Reject( group, now );
		}
	}

	/// <summary>A newly placed boombox joins the nearest group that is playing.</summary>
	internal void Attach( int cabinet )
	{
		if ( where( cabinet ) != null && Holding( cabinet ) == null && Nearest( cabinet, true ) is { } group ) Add( group, cabinet );
	}

	void Add( Group group, int cabinet )
	{
		group.State = group.State with { Cabinets = group.State.Cabinets.Append( cabinet ).ToArray() };
		notes.RemoveAll( n => n.Note.Cabinets.Contains( cabinet ) );
		Version++;
	}

	/// <summary>Let a private group cover the same cabinets as the lobby's.</summary>
	internal void Cover( int cabinet, int[] cabinets )
	{
		if ( Holding( cabinet ) is not { } group ) return;
		foreach ( int other in cabinets )
			if ( group.State.Cabinets.Length < SpeakerLimit && Holding( other ) == null && where( other ) != null ) Add( group, other );
	}

	Group Nearest( int cabinet, bool playing )
	{
		var near = Nearest( State.Groups, cabinet, where, playing ).Group;
		return near == null ? null : groups.First( g => g.State.Id == near.Id );
	}

	/// <summary>The closest group with room for one more, by its closest speaker.</summary>
	internal static (RadioGroup Group, float Distance) Nearest( IEnumerable<RadioGroup> groups, int cabinet, Func<int, Vector3?> where, bool playing )
	{
		RadioGroup nearest = null;
		float best = float.MaxValue;
		if ( where( cabinet ) is not { } at ) return (null, best);
		foreach ( var group in groups )
		{
			if ( playing && group.Paused || group.Cabinets.Length >= SpeakerLimit ) continue;
			foreach ( int other in group.Cabinets )
			{
				if ( where( other ) is not { } point ) continue;
				float distance = (point - at).LengthSquared;
				if ( distance >= best ) continue;
				best = distance;
				nearest = group;
			}
		}
		return (nearest, best);
	}
}
