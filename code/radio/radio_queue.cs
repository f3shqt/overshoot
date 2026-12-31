namespace Overshoot;

/// <summary>The order of one group. A pass visits every track once. Unplayable tracks sit out the rest of the pass,
/// and a pass in which nothing played ends the music, so failures can never go round for ever.</summary>
internal sealed class RadioQueue
{
	readonly HashSet<(int, string)> played = new(), unplayable = new();
	readonly Random random;
	bool shuffle;

	internal RadioQueue( bool shuffle, Random random )
	{
		this.shuffle = shuffle;
		this.random = random;
	}

	internal void StartPass( RadioTrack first )
	{
		ForgetPass();
		played.Add( first.Key );
	}

	void ForgetPass()
	{
		played.Clear();
		unplayable.Clear();
	}

	internal void SetShuffle( bool shuffle, RadioTrack current )
	{
		this.shuffle = shuffle;
		StartPass( current );
	}

	internal void Reject( RadioTrack track )
	{
		played.Remove( track.Key );
		unplayable.Add( track.Key );
	}

	internal RadioTrack? Next( IReadOnlyList<RadioTrack> sortedTracks, RadioTrack current )
	{
		var candidates = sortedTracks.Where( t => !played.Contains( t.Key ) && !unplayable.Contains( t.Key ) ).ToList();
		if ( candidates.Count == 0 )
		{
			bool nothingPlayed = !sortedTracks.Any( t => played.Contains( t.Key ) );
			if ( nothingPlayed ) return null;
			ForgetPass();
			candidates = sortedTracks.Where( t => t.Key != current.Key ).ToList();
			if ( candidates.Count == 0 ) candidates = sortedTracks.ToList();
		}
		var next = candidates[shuffle ? random.Next( candidates.Count ) : IndexAfter( candidates, current )];
		played.Add( next.Key );
		return next;
	}

	static int IndexAfter( List<RadioTrack> sortedTracks, RadioTrack current ) =>
		Math.Max( 0, sortedTracks.FindIndex( t => RadioTrack.Compare( t, current ) > 0 ) );
}
