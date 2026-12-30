namespace Overshoot;

/// <summary>Carries one player's boombox requests to the host. It sits on every rider.</summary>
public sealed class RiderRadio : Component
{
	Rider rider;
	Rider Rider => rider.IsValid() ? rider : rider = GetComponent<Rider>();
	double nextRefresh;

	[Rpc.Host( NetFlags.OwnerOnly )]
	internal void Ask( RadioAction action, int cabinet, int slot, int revision, int index, bool shuffle )
	{
		if ( !Rider.IsValid() || Radio.Lobby is not { } link ) return;
		if ( link.Control( Rider, action, cabinet, new( slot, revision, index, null ), shuffle ) is { } reason ) Answer( reason );
	}

	[Rpc.Owner( NetFlags.HostOnly )]
	void Answer( string reason )
	{
		if ( !IsProxy ) Radio.Current?.Say( reason );
	}

	[Rpc.Host( NetFlags.OwnerOnly )]
	internal void Publish( byte[] titles )
	{
		if ( Rider.IsValid() ) Radio.Lobby?.Publish( Rider.Slot, titles );
	}

	[Rpc.Host( NetFlags.OwnerOnly )]
	internal void Refresh()
	{
		if ( !Rider.IsValid() || RealTime.NowDouble < nextRefresh ) return;
		nextRefresh = RealTime.NowDouble + 1.5;
		Radio.Lobby?.SendTitles( Rpc.Caller );
	}

	[Rpc.Host( NetFlags.OwnerOnly )]
	internal void Report( int group, int epoch, bool failed )
	{
		if ( !Rider.IsValid() || Radio.Lobby is not { } link || Networking.IsClient ) return;
		if ( failed ) link.Host.Failed( Rider.Slot, group, epoch, RealTime.NowDouble );
		else link.Host.Finished( Rider.Slot, group, epoch, RealTime.NowDouble );
	}

	[Rpc.Host( NetFlags.OwnerOnly | NetFlags.Unreliable )]
	internal void Send( int group, int epoch, int sequence, byte[] block )
	{
		if ( Rider.IsValid() ) Radio.Lobby?.Transmit( Rider.Slot, group, epoch, sequence, block );
	}
}
