namespace Overshoot;

public sealed class RadioLink : Component
{
	// More than the panel's own reach, because the host sees a rider late.
	const float HostReach = 360;
	const double PresenceCheckSeconds = 1;
	const int AbsentChecksBeforeForgetting = 5;

	[Sync( SyncFlags.FromHost )] public string Published { get; private set; }

	readonly SlotCooldown controlCooldown = new( .08 ), publishCooldown = new( .5 );
	readonly Dictionary<int, int> absentChecks = new();
	RadioHost host;
	RadioState state = RadioState.Empty;
	string parsedSnapshot;
	int publishedVersion = -1;
	double nextPresenceCheck;

	internal RadioHost Host => host ??= new( Radio.CabinetPoint );

	static bool FriendsAreConnected => Connection.All.Count > 1;

	internal RadioState State
	{
		get
		{
			if ( parsedSnapshot == Published ) return state;
			parsedSnapshot = Published;
			return state = ParseOrEmpty( parsedSnapshot );
		}
	}

	static RadioState ParseOrEmpty( string snapshot )
	{
		if ( string.IsNullOrEmpty( snapshot ) ) return RadioState.Empty;
		try
		{
			var parsed = Json.Deserialize<RadioState>( snapshot );
			bool complete = parsed is { Shares: not null, Groups: not null, Notes: not null } && parsed.Groups.All( g => g?.Cabinets != null );
			return complete ? parsed : RadioState.Empty;
		}
		catch ( Exception ) { return RadioState.Empty; }
	}

	internal string ControlOrRefuse( Rider rider, RadioRequest request )
	{
		var session = Session.Current;
		bool isKnownAction = request.Action <= RadioAction.Unlink;
		if ( Networking.IsClient || !session.IsValid() || session.AtTitle || !rider.IsValid() || !isKnownAction ) return "Boombox unavailable";
		if ( !controlCooldown.TryStart( rider.Slot ) ) return "Try again in a moment";
		if ( !IsWithinReach( rider, request.Cabinet ) ) return "Move closer to the boombox";
		return Host.ControlOrRefuse( request, RealTime.NowDouble );
	}

	static bool IsWithinReach( Rider rider, int cabinet ) =>
		Radio.CabinetPoint( cabinet ) is { } point && (point - rider.WorldPosition).Length <= HostReach;

	internal void PublishOrWithdraw( int slot, byte[] titles )
	{
		if ( Networking.IsClient ) return;
		if ( titles == null || titles.Length == 0 ) Host.Withdraw( slot, RealTime.NowDouble );
		else if ( publishCooldown.TryStart( slot ) ) Publish( slot, titles );
	}

	void Publish( int slot, byte[] titles )
	{
		if ( RadioManifest.DecodeOrNull( titles ) is not { } library ) return;
		Host.Publish( slot, library, RealTime.NowDouble );
		if ( FriendsAreConnected ) Titles( slot, titles );
	}

	internal void Forget( int slot )
	{
		if ( Networking.IsClient ) return;
		Host.Withdraw( slot, RealTime.NowDouble );
		controlCooldown.Forget( slot );
		publishCooldown.Forget( slot );
		absentChecks.Remove( slot );
	}

	internal void SendTitles( Connection recipient )
	{
		if ( Networking.IsClient || recipient == null ) return;
		foreach ( var (slot, library) in Host.Libraries )
			using ( Rpc.FilterInclude( recipient ) ) Titles( slot, library.Encode() );
	}

	[Rpc.Broadcast( NetFlags.HostOnly )]
	void Titles( int slot, byte[] data )
	{
		if ( Networking.IsClient ) Radio.Current?.ReceiveTitles( slot, RadioManifest.DecodeOrNull( data ) );
	}

	internal void Transmit( int slot, int group, int epoch, int sequence, byte[] block )
	{
		if ( Networking.IsClient || !Host.TryAdmitFrame( slot, group, epoch, sequence, block, RealTime.NowDouble ) ) return;
		var radio = Radio.Current;
		if ( radio.IsValid() && slot != radio.Slot ) radio.Receive( group, epoch, sequence, block );
		if ( FriendsAreConnected ) Relay( group, epoch, sequence, block );
	}

	[Rpc.Broadcast( NetFlags.HostOnly | NetFlags.Unreliable )]
	void Relay( int group, int epoch, int sequence, byte[] block )
	{
		var radio = Radio.Current;
		if ( !Networking.IsClient || !radio.IsValid() ) return;
		bool sentBySomeoneElse = State.Groups.Any( g => g.Id == group && g.Slot != radio.Slot );
		if ( sentBySomeoneElse ) radio.Receive( group, epoch, sequence, block );
	}

	internal void UpdateAsHost()
	{
		double now = RealTime.NowDouble;
		Host.Tick( now );
		if ( now >= nextPresenceCheck )
		{
			nextPresenceCheck = now + PresenceCheckSeconds;
			ForgetAbsentPlayers();
		}
		if ( publishedVersion != Host.Version ) PublishSnapshot();
	}

	void ForgetAbsentPlayers()
	{
		var present = Scene.GetAll<Rider>().Select( r => r.Slot ).ToHashSet();
		foreach ( int slot in Host.Libraries.Keys.ToArray() )
		{
			// A rider can be missing for a moment while it spawns.
			absentChecks[slot] = present.Contains( slot ) ? 0 : absentChecks.GetValueOrDefault( slot ) + 1;
			if ( absentChecks[slot] >= AbsentChecksBeforeForgetting ) Forget( slot );
		}
	}

	void PublishSnapshot()
	{
		publishedVersion = Host.Version;
		state = Host.State;
		parsedSnapshot = Published = Json.Serialize( state );
	}
}
