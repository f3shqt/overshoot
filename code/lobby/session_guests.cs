namespace Overshoot;

public sealed partial class Session
{
	const int MaxGuests = Capacity - 1;
	const string FullMessage = "This world is full";

	readonly List<Guest> guests = new();
	int transferCount;

	bool HasRoomForGuest => guests.Count < MaxGuests;

	bool Component.INetworkListener.AcceptConnection( Connection connection, ref string reason )
	{
		if ( connection == Connection.Local || RefusalOrNull() is not { } refusal ) return true;
		reason = refusal;
		return false;
	}

	string RefusalOrNull()
	{
		if ( Busy || Opening ) return "This world is still loading";
		if ( !Online || AtTitle ) return "This world is closed";
		return HasRoomForGuest ? null : FullMessage;
	}

	void Component.INetworkListener.OnActive( Connection connection ) => FindOrWelcome( connection );

	void WelcomeConnectedGuests()
	{
		foreach ( var connection in Connection.All.Where( connection => connection.IsActive ).ToArray() ) FindOrWelcome( connection );
	}

	Guest FindOrWelcome( Connection connection )
	{
		if ( !Host || !Online || Busy || AtTitle || connection == null || connection == Connection.Local ) return null;
		if ( FindGuest( connection ) is { } known ) return known;
		if ( !HasRoomForGuest )
		{
			connection.Kick( FullMessage );
			return null;
		}
		var guest = new Guest( connection, FirstFreeSlot() );
		guests.Add( guest );
		return guest;
	}

	Guest FindGuest( Connection connection ) => guests.FirstOrDefault( guest => guest.Connection.Id == connection?.Id );

	int FirstFreeSlot() => Enumerable.Range( HostSlot + 1, MaxGuests ).First( slot => guests.All( guest => guest.Slot != slot ) );

	internal void WorldRequested( Connection caller )
	{
		if ( FindOrWelcome( caller ) is not { } guest || !guest.TryStartWorldRequest() ) return;
		var world = CourseState.Capture( Course ).Encode();
		transferCount++;
		guest.QueueWorld( WorldChunk.Split( transferCount, world ) );
	}

	// One chunk each per frame keeps the line free for movement.
	void SendWorldToGuests()
	{
		if ( !Host || !Online || !Link.IsValid() ) return;
		foreach ( var guest in guests ) guest.SendNextChunk( Link );
	}

	internal void GuestArrived( Connection caller )
	{
		if ( FindOrWelcome( caller ) is not { HasWorld: true, HasRider: false } guest ) return;
		if ( !guest.ArrivalsAndRefusals.Take( RealTime.NowDouble ) ) return;
		guest.HasRider = RiderSpawner.TrySpawn( this, guest.Connection, guest.Slot );
		if ( guest.HasRider ) Notify( $"{guest.Name} joined" );
	}

	internal void ChangeRequested( Connection caller, byte[] bytes )
	{
		if ( FindGuest( caller ) is not { HasRider: true } guest || Busy || AtTitle || Course == null || !Link.IsValid() ) return;
		if ( !guest.Changes.Take( RealTime.NowDouble ) ) return;
		var change = bytes == null || bytes.Length > MaxRequestBytes ? null : Change.DecodeOrNull( bytes );
		var problem = change == null ? "That did not work" : CommitOrExplain( change, guest.Slot );
		if ( problem != null && guest.ArrivalsAndRefusals.Take( RealTime.NowDouble ) ) Link.SendNotice( guest.Connection, problem );
	}

	void Component.INetworkListener.OnDisconnected( Connection connection )
	{
		if ( !Host || AtTitle || FindGuest( connection ) is not { } guest ) return;
		guests.Remove( guest );
		// Stop the music first. The engine may already have removed the rider itself.
		StopMusicFrom( guest.Slot );
		foreach ( var rider in Scene.GetAll<Rider>().Where( rider => rider.Slot == guest.Slot ).ToArray() ) rider.GameObject.Destroy();
		if ( guest.HasRider ) Notify( $"{guest.Name} left" );
	}
}
