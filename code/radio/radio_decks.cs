namespace Overshoot;

internal sealed class RadioDecks
{
	readonly Dictionary<int, RadioDeck> decks = new();
	readonly bool isPrivate;

	internal IEnumerable<RadioDeck> All => decks.Values;

	internal RadioDecks( bool isPrivate ) => this.isPrivate = isPrivate;

	internal RadioDeck ForGroup( int id ) => decks.GetValueOrDefault( id );

	internal bool PlaysAt( int cabinet ) => decks.Values.Any( d => d.State.Has( cabinet ) );

	internal void Follow( Radio radio, RadioGroup[] groups )
	{
		foreach ( var group in groups )
		{
			if ( !decks.TryGetValue( group.Id, out var deck ) ) decks[group.Id] = deck = new( radio, isPrivate );
			if ( deck.State != group ) deck.Apply( group );
		}
		foreach ( int id in decks.Keys.Except( groups.Select( g => g.Id ) ).ToArray() )
		{
			decks[id].Clear();
			decks.Remove( id );
		}
	}

	internal void Clear()
	{
		foreach ( var deck in decks.Values ) deck.Clear();
		decks.Clear();
	}
}
