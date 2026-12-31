namespace Overshoot;

public sealed class RiderRadio : Component
{
	const double RefreshCooldownSeconds = 1.5;

	Rider rider;
	double nextRefreshAt;

	Rider Rider => rider.IsValid() ? rider : rider = GetComponent<Rider>();

	[Rpc.Host( NetFlags.OwnerOnly )]
	internal void Ask( RadioAction action, int cabinet, int slot, int revision, int index, bool shuffle )
	{
		if ( !Rider.IsValid() || Radio.Lobby is not { } link ) return;
		var request = new RadioRequest( action, cabinet, new( slot, revision, index, null ), shuffle );
		if ( link.ControlOrRefuse( Rider, request ) is { } refusal ) Answer( refusal );
	}

	[Rpc.Owner( NetFlags.HostOnly )]
	void Answer( string reason )
	{
		if ( !IsProxy ) Radio.Current?.ShowMessage( reason );
	}

	[Rpc.Host( NetFlags.OwnerOnly )]
	internal void Publish( byte[] titles )
	{
		if ( Rider.IsValid() ) Radio.Lobby?.PublishOrWithdraw( Rider.Slot, titles );
	}

	[Rpc.Host( NetFlags.OwnerOnly )]
	internal void Refresh()
	{
		if ( !Rider.IsValid() || RealTime.NowDouble < nextRefreshAt ) return;
		nextRefreshAt = RealTime.NowDouble + RefreshCooldownSeconds;
		Radio.Lobby?.SendTitles( Rpc.Caller );
	}

	[Rpc.Host( NetFlags.OwnerOnly )]
	internal void Report( int group, int epoch, bool failed )
	{
		if ( !Rider.IsValid() || Radio.Lobby is not { } link || Networking.IsClient ) return;
		link.Host.ReportEnd( Rider.Slot, group, epoch, failed, RealTime.NowDouble );
	}

	[Rpc.Host( NetFlags.OwnerOnly | NetFlags.Unreliable )]
	internal void Send( int group, int epoch, int sequence, byte[] block )
	{
		if ( Rider.IsValid() ) Radio.Lobby?.Transmit( Rider.Slot, group, epoch, sequence, block );
	}
}
