namespace Overshoot;

internal sealed class Guest
{
	const float SecondsBetweenWorldRequests = 2;

	readonly Queue<WorldChunk> unsentChunks = new();
	RealTimeUntil nextWorldRequest;

	public Connection Connection { get; }
	public int Slot { get; }
	public string Name { get; }
	public bool HasWorld { get; private set; }
	public bool HasRider { get; set; }
	public Allowance Changes { get; } = new( perSecond: 40, burst: 80 );
	public Allowance ArrivalsAndRefusals { get; } = new( perSecond: 2, burst: 10 );

	public Guest( Connection connection, int slot )
	{
		Connection = connection;
		Slot = slot;
		Name = connection.DisplayName;
	}

	public bool TryStartWorldRequest()
	{
		if ( !nextWorldRequest ) return false;
		nextWorldRequest = SecondsBetweenWorldRequests;
		return true;
	}

	public void QueueWorld( WorldChunk[] chunks )
	{
		unsentChunks.Clear();
		foreach ( var chunk in chunks ) unsentChunks.Enqueue( chunk );
	}

	public void SendNextChunk( Link link )
	{
		if ( !unsentChunks.TryPeek( out var chunk ) ) return;
		link.SendChunk( Connection, chunk );
		unsentChunks.Dequeue();
		if ( unsentChunks.Count == 0 ) HasWorld = true;
	}
}
