namespace Overshoot;

internal sealed class GuestHost( Session session )
{
	const int MaxGuests = Session.Capacity - 1;
	const string FullMessage = "This world is full";

	readonly List<Guest> guests = new();
	int transferCount;

	public int Count => guests.Count;

	bool HasRoom => guests.Count < MaxGuests;
	bool IsOpen => session.Host && session.Online && !session.Busy && !session.AtTitle;

	public string RefusalOrNull()
	{
		if ( session.Busy || session.Opening ) return "This world is still loading";
		if ( !session.Online || session.AtTitle ) return "This world is closed";
		return HasRoom ? null : FullMessage;
	}

	public void WelcomeConnected()
	{
		foreach ( var connection in Connection.All.Where( connection => connection.IsActive ).ToArray() ) FindOrWelcome( connection );
	}

	public Guest FindOrWelcome( Connection connection )
	{
		if ( !IsOpen || connection == null || connection == Connection.Local ) return null;
		if ( Find( connection ) is { } known ) return known;
		if ( !HasRoom )
		{
			connection.Kick( FullMessage );
			return null;
		}
		var guest = new Guest( connection, FirstFreeSlot() );
		guests.Add( guest );
		return guest;
	}

	Guest Find( Connection connection ) => guests.FirstOrDefault( guest => guest.Connection.Id == connection?.Id );

	int FirstFreeSlot() => Enumerable.Range( Session.HostSlot + 1, MaxGuests ).First( slot => guests.All( guest => guest.Slot != slot ) );

	public void WorldRequested( Connection caller )
	{
		if ( FindOrWelcome( caller ) is not { } guest || !guest.TryStartWorldRequest() ) return;
		var world = CourseState.Capture( session.Course ).Encode();
		transferCount++;
		guest.QueueWorld( WorldChunk.Split( transferCount, world ) );
	}

	// One chunk each per frame keeps the line free for movement.
	public void SendWorlds()
	{
		if ( !IsOpen || !session.Link.IsValid() ) return;
		foreach ( var guest in guests ) guest.SendNextChunk( session.Link );
	}

	public void Arrived( Connection caller )
	{
		if ( FindOrWelcome( caller ) is not { HasWorld: true, HasRider: false } guest ) return;
		if ( !guest.ArrivalsAndRefusals.Take( RealTime.NowDouble ) ) return;
		guest.HasRider = RiderSpawner.TrySpawn( session, guest.Connection, guest.Slot );
		if ( guest.HasRider ) session.Notify( $"{guest.Name} joined" );
	}

	public void ChangeRequested( Connection caller, byte[] bytes )
	{
		if ( !IsOpen || Find( caller ) is not { HasRider: true } guest || !session.Link.IsValid() ) return;
		if ( !guest.Changes.Take( RealTime.NowDouble ) ) return;
		var change = bytes == null || bytes.Length > Link.MaxRequestBytes ? null : Change.DecodeOrNull( bytes );
		var problem = change == null ? "That did not work" : session.CommitOrExplain( change, guest.Slot );
		if ( problem != null && guest.ArrivalsAndRefusals.Take( RealTime.NowDouble ) ) session.Link.SendNotice( guest.Connection, problem );
	}

	public void Left( Connection connection )
	{
		if ( Find( connection ) is not { } guest ) return;
		guests.Remove( guest );
		// Stop the music first. The engine may already have removed the rider itself.
		session.StopMusicFrom( guest.Slot );
		foreach ( var rider in session.Scene.GetAll<Rider>().Where( rider => rider.Slot == guest.Slot ).ToArray() ) rider.GameObject.Destroy();
		if ( guest.HasRider ) session.Notify( $"{guest.Name} left" );
	}

	public void Clear() => guests.Clear();
}
