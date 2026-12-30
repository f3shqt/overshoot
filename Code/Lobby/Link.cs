namespace Overshoot;

/// <summary>The host's networked object. It only carries messages: <see cref="Session"/> decides what they mean.</summary>
public sealed class Link : Component
{
	[Sync( SyncFlags.FromHost )] public string Preset { get; internal set; } = "";
	[Sync( SyncFlags.FromHost )] public string World { get; internal set; } = "";
	/// <summary>Lets a client notice that the very last change never arrived.</summary>
	[Sync( SyncFlags.FromHost )] public int Revision { get; internal set; }

	static Session Hosting => Networking.IsHost && Session.Current.IsValid() ? Session.Current : null;
	Session Joined => Networking.IsClient && Session.Current.IsValid() ? Session.Current : null;

	/// <summary>A client asks for the whole course, when it joins or after it lost something.</summary>
	[Rpc.Host] internal void RequestWorld() => Hosting?.WorldRequested( Rpc.Caller );
	/// <summary>The client has built the world, so its rider has something to stand on.</summary>
	[Rpc.Host] internal void Arrived() => Hosting?.GuestArrived( Rpc.Caller );
	[Rpc.Host] internal void Request( byte[] change ) => Hosting?.ChangeRequested( Rpc.Caller, change );

	[Rpc.Broadcast( NetFlags.HostOnly )] internal void Commit( int revision, byte[] change ) => Joined?.CommitReceived( revision, change );
	[Rpc.Broadcast( NetFlags.HostOnly )] void Chunk( int transfer, int index, int count, byte[] data ) => Joined?.ChunkReceived( transfer, index, count, data );
	[Rpc.Broadcast( NetFlags.HostOnly )] void Tell( string text ) => Joined?.Notify( text );

	internal void ChunkTo( Connection guest, int transfer, int index, int count, byte[] data )
	{
		using ( Rpc.FilterInclude( guest ) ) Chunk( transfer, index, count, data );
	}

	internal void TellTo( Connection guest, string text )
	{
		using ( Rpc.FilterInclude( guest ) ) Tell( text );
	}
}
