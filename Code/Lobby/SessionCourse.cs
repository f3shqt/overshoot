namespace Overshoot;

/// <summary>Shared changes, joining and catching up.</summary>
public sealed partial class Session
{
	/// <summary>An accepted change, in final numbered form, on every machine. Author is the player slot, or -1 when a
	/// client had to catch up from a snapshot.</summary>
	public event Action<Change> Committed;

	// ---- Changes

	/// <summary>Ask the host to make a change. Refusals come back as a Notice.</summary>
	public void Submit( Change change )
	{
		if ( AtTitle || Busy || Course == null || change == null || change.Empty ) return;
		if ( Host )
		{
			if ( Commit( change, Local.IsValid() ? Local.Slot : 0 ) is { } problem ) Notify( problem );
			return;
		}
		if ( !Link.IsValid() ) return;
		var bytes = change.Encode();
		if ( bytes.Length > MaxRequest ) Notify( "Too many pieces at once" );
		else Link.Request( bytes );
	}

	const int MaxRequest = 96 * 1024;

	/// <summary>Host only. Null when the change was made.</summary>
	string Commit( Change request, int author )
	{
		// Decode refuses longer lists, so they must never be sent out.
		if ( request.Hidden.Length > Change.MaxScenery || request.Shown.Length > Change.MaxScenery ) return "Too many rocks at once";
		if ( Course.Check( request, Bodies( request ).ToArray() ) is { } problem ) return problem;
		var change = Course.Number( request, author );
		int revision = Course.Revision + 1;
		// Send before applying. A listener may submit another change, which must go out after this one.
		if ( Link.IsValid() )
		{
			Link.Revision = revision;
			if ( Online ) Link.Commit( revision, change.Encode() );
		}
		Course.Apply( change );
		Committed?.Invoke( change );
		return null;
	}

	/// <summary>World boxes of riders and vehicles. A change may not bury any of them.</summary>
	/// <param name="change">A buggy moved by this change does not block its own new place.</param>
	public IEnumerable<BBox> Bodies( Change change = null )
	{
		foreach ( var buggy in Scene.GetAll<Buggy>() )
			if ( change == null || !change.Removed.Any( p => p.Id == buggy.PieceId ) ) yield return buggy.Body;
		foreach ( var rider in Scene.GetAll<Rider>() )
			if ( rider.Controller.IsValid() && !rider.Vehicle.IsValid() ) yield return rider.Body;
	}

	// ---- Host side of joining

	sealed class Guest
	{
		public Connection Peer;
		public int Slot;
		public string Name;
		public bool Spawned, Served;
		public byte[][] Parts;
		public int Next, Transfer;
		public RealTimeUntil NextWorld;
		public readonly Allowance Edits = new( 40, 80 ), Calls = new( 2, 10 );
	}

	readonly List<Guest> guests = new();
	int transfers;

	bool Component.INetworkListener.AcceptConnection( Connection connection, ref string reason )
	{
		if ( connection == Connection.Local ) return true;
		reason = Busy || Opening ? "This world is still loading" : !Online || AtTitle ? "This world is closed" : guests.Count >= Capacity - 1 ? "This world is full" : reason;
		return Online && !Busy && !AtTitle && guests.Count < Capacity - 1;
	}

	void Component.INetworkListener.OnActive( Connection connection ) => Welcome( connection );

	/// <summary>Reserve a slot. The rider waits until its owner has built the world.</summary>
	Guest Welcome( Connection peer )
	{
		if ( !Host || !Online || Busy || AtTitle || peer == null || peer == Connection.Local ) return null;
		var guest = guests.FirstOrDefault( g => g.Peer.Id == peer.Id );
		if ( guest != null ) return guest;
		int slot = Enumerable.Range( 1, Capacity - 1 ).FirstOrDefault( s => guests.All( g => g.Slot != s ) );
		if ( slot == 0 ) { peer.Kick( "This world is full" ); return null; }
		guest = new Guest { Peer = peer, Slot = slot, Name = peer.DisplayName };
		guests.Add( guest );
		return guest;
	}

	internal void WorldRequested( Connection caller )
	{
		if ( Welcome( caller ) is not { } guest || !guest.NextWorld ) return;
		guest.NextWorld = 2;
		guest.Parts = Parcel.Split( CourseState.Capture( Course ).Encode() );
		guest.Transfer = ++transfers;
		guest.Next = 0;
	}

	void PumpGuests()
	{
		if ( !Host || !Online || !Link.IsValid() ) return;
		// One part each per frame keeps the line free for movement.
		foreach ( var guest in guests )
		{
			if ( guest.Parts == null ) continue;
			Link.ChunkTo( guest.Peer, guest.Transfer, guest.Next, guest.Parts.Length, guest.Parts[guest.Next] );
			if ( ++guest.Next < guest.Parts.Length ) continue;
			guest.Parts = null;
			guest.Served = true;
		}
	}

	internal void GuestArrived( Connection caller )
	{
		if ( Welcome( caller ) is not { } guest || !guest.Served || guest.Spawned || !guest.Calls.Take( RealTime.NowDouble ) ) return;
		guest.Spawned = Spawn( guest.Peer, guest.Slot );
		if ( guest.Spawned ) Notify( $"{guest.Name} joined" );
	}

	internal void ChangeRequested( Connection caller, byte[] bytes )
	{
		var guest = guests.FirstOrDefault( g => g.Peer.Id == caller?.Id );
		// Only someone who is standing in the world may build in it.
		if ( guest is not { Spawned: true } || Busy || AtTitle || Course == null || !Link.IsValid() ) return;
		if ( !guest.Edits.Take( RealTime.NowDouble ) ) return;
		var change = bytes == null || bytes.Length > MaxRequest ? null : Change.Decode( bytes );
		var problem = change == null ? "That did not work" : Commit( change, guest.Slot );
		if ( problem != null && guest.Calls.Take( RealTime.NowDouble ) ) Link.TellTo( guest.Peer, problem );
	}

	void Component.INetworkListener.OnDisconnected( Connection connection )
	{
		if ( !Host || AtTitle ) return;
		var guest = guests.FirstOrDefault( g => g.Peer.Id == connection.Id );
		if ( guest == null ) return;
		guests.Remove( guest );
		// Free the seat and stop the music first. The engine may already have removed the rider itself.
		Buggy.Forget( guest.Slot );
		Radio.Current?.Forget( guest.Slot );
		foreach ( var rider in Scene.GetAll<Rider>().Where( r => r.Slot == guest.Slot ).ToArray() ) rider.GameObject.Destroy();
		if ( guest.Spawned ) Notify( $"{guest.Name} left" );
	}

	// ---- Client side

	ChangeFeed feed;
	Parcel parcel;
	RealTimeUntil askAgain, giveUp;
	bool missing;
	int reached;

	void Join()
	{
		AtTitle = false;
		Busy = Online = true;
		Status = "Joining your friends…";
		timeout = 45;
		feed = new();
		parcel = new();
		askAgain = 0;
	}

	void PumpJoin()
	{
		if ( !Link.IsValid() )
		{
			Link = Scene.GetAll<Link>().FirstOrDefault();
			if ( !Link.IsValid() ) return;
			WorldName = Link.World;
		}
		if ( Course != null ) PumpCourse();
		if ( !askAgain ) return;
		// Either message can be sent twice. The host ignores a repeat.
		askAgain = 5;
		if ( Course == null ) Link.RequestWorld();
		else Link.Arrived();
	}

	internal void ChunkReceived( int transfer, int index, int count, byte[] data )
	{
		if ( parcel == null ) return;
		if ( Busy ) { timeout = 30; askAgain = 5; Status = $"Loading the world…  {100 * (index + 1) / Math.Max( 1, count )}%"; }
		if ( parcel.Add( transfer, index, count, data ) is not { } whole ) return;
		var state = CourseState.Decode( whole );
		var preset = state == null ? null : Worlds.Find( state.Preset );
		if ( preset == null )
		{
			if ( Course != null ) return;
			Networking.Disconnect();
			if ( IsValid ) ShowTitle( "Your friend is playing a different version." );
			return;
		}
		// Changes may have overtaken an older snapshot.
		if ( Course != null && state.Revision < feed.Revision ) return;
		using var scope = Scene.Push();
		var fresh = state.Build( preset, out int dropped );
		if ( dropped > 0 ) Notify( "Some parts could not be shown" );
		if ( Course == null )
		{
			CreateWorld( fresh, false );
			feed.Snapshot( state.Revision );
			askAgain = 0;
			return;
		}
		var change = CourseState.Between( Course, fresh );
		feed.Snapshot( state.Revision );
		if ( !change.Empty ) Course.Apply( change );
		Course.Resume( state.Revision, state.NextId );
		if ( !change.Empty ) Committed?.Invoke( change );
	}

	internal void CommitReceived( int revision, byte[] change ) => feed?.Receive( revision, change );

	/// <summary>Client only. Apply whatever is next in line, and ask for a fresh copy when something never came.</summary>
	void PumpCourse()
	{
		if ( Host || feed == null || Course == null ) return;
		while ( feed.Next( out var bytes ) )
		{
			var change = Change.Decode( bytes );
			if ( change == null ) { feed.Lose(); break; }
			Course.Apply( change );
			Committed?.Invoke( change );
			if ( Course == null ) return;
		}
		if ( Link.IsValid() ) feed.Hear( Link.Revision );
		bool lost = feed.Missing || !feed.Synced;
		// The number can arrive before the change itself. Only a feed that stands still has lost something.
		if ( lost && (!missing || reached != feed.Revision) ) giveUp = 1.5f;
		missing = lost;
		reached = feed.Revision;
		if ( !lost || !giveUp || !Link.IsValid() ) return;
		giveUp = 5;
		Link.RequestWorld();
	}
}
