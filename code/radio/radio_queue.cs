namespace Overshoot;

/// <summary>The order of one group. A pass visits every track once. Bad tracks sit out the rest of the pass,
/// and a pass in which nothing played ends the music, so failures can never go round for ever.</summary>
internal sealed class RadioQueue
{
	readonly HashSet<(int, string)> played = new(), bad = new();
	readonly Random random;
	internal bool Shuffle { get; private set; }

	internal RadioQueue( bool shuffle, Random random = null )
	{
		Shuffle = shuffle;
		this.random = random ?? new Random();
	}

	/// <summary>Somebody chose this track. A new pass starts from it.</summary>
	internal void Start( RadioTrack track )
	{
		played.Clear();
		bad.Clear();
		played.Add( track.Key );
	}

	internal void SetShuffle( bool shuffle, RadioTrack current )
	{
		if ( Shuffle == shuffle ) return;
		Shuffle = shuffle;
		Start( current );
	}

	internal void Reject( RadioTrack track )
	{
		played.Remove( track.Key );
		bad.Add( track.Key );
	}

	/// <summary>Expects the combined list in its usual order. Null when nothing in it can play.</summary>
	internal RadioTrack? Next( IReadOnlyList<RadioTrack> list, RadioTrack current )
	{
		var open = list.Where( t => !played.Contains( t.Key ) && !bad.Contains( t.Key ) ).ToList();
		if ( open.Count == 0 )
		{
			if ( !list.Any( t => played.Contains( t.Key ) ) ) return null;
			played.Clear();
			bad.Clear();
			open = list.Where( t => t.Key != current.Key ).ToList();
			if ( open.Count == 0 ) open = list.ToList();
		}
		int pick = Shuffle ? random.Next( open.Count ) : Math.Max( 0, open.FindIndex( t => RadioTrack.Compare( t, current ) > 0 ) );
		played.Add( open[pick].Key );
		return open[pick];
	}
}
