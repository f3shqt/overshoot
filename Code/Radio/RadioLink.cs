namespace Overshoot;

/// <summary>The lobby's music on the host's networked object. The host decides, everybody else follows.</summary>
public sealed class RadioLink : Component
{
	// All groups in a single snapshot, so a late joiner gets everything at once. Frames never touch it.
	[Sync( SyncFlags.FromHost )] public string Published { get; private set; }
	string read;
	RadioState state = RadioState.Empty;
	int version = -1;
	double nextCheck;
	readonly Dictionary<int, int> missing = new();
	readonly Dictionary<int, double> nextAsk = new(), nextList = new();
	RadioHost host;
	/// <summary>Host only.</summary>
	internal RadioHost Host => host ??= new( Radio.CabinetPoint );

	internal RadioState State
	{
		get
		{
			if ( read == Published ) return state;
			read = Published;
			RadioState next = null;
			try { if ( !string.IsNullOrEmpty( read ) ) next = Json.Deserialize<RadioState>( read ); }
			catch ( Exception ) { }
			return state = next is { Shares: not null, Groups: not null, Notes: not null } && next.Groups.All( g => g?.Cabinets != null ) ? next : RadioState.Empty;
		}
	}

	static bool Early( Dictionary<int, double> times, int slot, double wait )
	{
		double now = RealTime.NowDouble;
		if ( times.TryGetValue( slot, out var next ) && now < next ) return true;
		times[slot] = now + wait;
		return false;
	}

	internal string Control( Rider rider, RadioAction action, int cabinet, RadioTrack track, bool shuffle )
	{
		var session = Session.Current;
		if ( Networking.IsClient || !session.IsValid() || session.AtTitle || !rider.IsValid() || action > RadioAction.Unlink ) return "Boombox unavailable";
		if ( Early( nextAsk, rider.Slot, .08 ) ) return "Try again in a moment";
		if ( Radio.CabinetPoint( cabinet ) is not { } point || !((point - rider.WorldPosition).Length <= Radio.HostReach) ) return "Move closer to the boombox";
		return Host.Control( action, cabinet, track, shuffle, RealTime.NowDouble );
	}

	/// <summary>A null or empty list withdraws the library. That is never refused or delayed.</summary>
	internal void Publish( int slot, byte[] data )
	{
		if ( Networking.IsClient ) return;
		RadioManifest list = null;
		if ( data?.Length > 0 )
		{
			if ( Early( nextList, slot, .5 ) || (list = RadioManifest.Decode( data )) == null ) return;
		}
		Host.Publish( slot, list, RealTime.NowDouble );
		if ( list != null && Connection.All.Count > 1 ) Titles( slot, data );
	}

	internal void Forget( int slot )
	{
		if ( Networking.IsClient ) return;
		Host.Publish( slot, null, RealTime.NowDouble );
		nextAsk.Remove( slot );
		nextList.Remove( slot );
		missing.Remove( slot );
	}

	/// <summary>Somebody joined late or missed a list.</summary>
	internal void SendTitles( Connection to )
	{
		if ( Networking.IsClient || to == null ) return;
		foreach ( var (slot, list) in Host.Libraries )
			using ( Rpc.FilterInclude( to ) ) Titles( slot, list.Encode() );
	}

	[Rpc.Broadcast( NetFlags.HostOnly )]
	void Titles( int slot, byte[] data )
	{
		if ( Networking.IsClient ) Radio.Current?.Shelve( slot, RadioManifest.Decode( data ) );
	}

	internal void Transmit( int slot, int group, int epoch, int sequence, byte[] block )
	{
		if ( Networking.IsClient || !Host.Frame( slot, group, epoch, sequence, block, RealTime.NowDouble ) ) return;
		var radio = Radio.Current;
		if ( radio.IsValid() && slot != radio.Slot ) radio.Receive( group, epoch, sequence, block );
		if ( Connection.All.Count > 1 ) Relay( group, epoch, sequence, block );
	}

	[Rpc.Broadcast( NetFlags.HostOnly | NetFlags.Unreliable )]
	void Relay( int group, int epoch, int sequence, byte[] block )
	{
		var radio = Radio.Current;
		if ( !Networking.IsClient || !radio.IsValid() ) return;
		// The player who sent it already has it.
		foreach ( var station in State.Groups )
			if ( station.Id == group && station.Slot != radio.Slot ) radio.Receive( group, epoch, sequence, block );
	}

	/// <summary>Host only, every frame before the speakers.</summary>
	internal void Drive()
	{
		double now = RealTime.NowDouble;
		Host.Tick( now );
		if ( now >= nextCheck )
		{
			// Session reports leavers. This catches anyone it missed, without punishing a slow spawn.
			nextCheck = now + 1;
			var present = Scene.GetAll<Rider>().Select( r => r.Slot ).ToHashSet();
			foreach ( int slot in Host.Libraries.Keys.ToArray() )
			{
				missing[slot] = present.Contains( slot ) ? 0 : missing.GetValueOrDefault( slot ) + 1;
				if ( missing[slot] >= 5 ) Forget( slot );
			}
		}
		if ( version == Host.Version ) return;
		version = Host.Version;
		state = Host.State;
		read = Published = Json.Serialize( state );
	}
}
