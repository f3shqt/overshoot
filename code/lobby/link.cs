namespace Overshoot;

public sealed class Link : Component
{
	internal const int MaxRequestBytes = 96 * 1024;

	[Sync( SyncFlags.FromHost )] public string Preset { get; internal set; } = "";
	[Sync( SyncFlags.FromHost )] public string World { get; internal set; } = "";
	[Sync( SyncFlags.FromHost )] public int Revision { get; internal set; }

	static GuestHost Guests => Networking.IsHost && Session.Current.IsValid() ? Session.Current.Guests : null;
	static Session ClientSession => Networking.IsClient && Session.Current.IsValid() ? Session.Current : null;

	[Rpc.Host] internal void RequestWorld() => Guests?.WorldRequested( Rpc.Caller );
	[Rpc.Host] internal void Arrived() => Guests?.Arrived( Rpc.Caller );
	[Rpc.Host] internal void Request( byte[] change ) => Guests?.ChangeRequested( Rpc.Caller, change );

	[Rpc.Broadcast( NetFlags.HostOnly )] internal void Commit( int revision, byte[] change ) => ClientSession?.Joined?.CommitReceived( revision, change );
	[Rpc.Broadcast( NetFlags.HostOnly )] void Chunk( int transfer, int index, int count, byte[] data ) => ClientSession?.Joined?.ChunkReceived( new( transfer, index, count, data ) );
	[Rpc.Broadcast( NetFlags.HostOnly )] void Tell( string text ) => ClientSession?.Notify( text );

	internal void SendChunk( Connection guest, WorldChunk chunk )
	{
		using ( Rpc.FilterInclude( guest ) ) Chunk( chunk.Transfer, chunk.Index, chunk.Count, chunk.Data );
	}

	internal void SendNotice( Connection guest, string text )
	{
		using ( Rpc.FilterInclude( guest ) ) Tell( text );
	}
}
