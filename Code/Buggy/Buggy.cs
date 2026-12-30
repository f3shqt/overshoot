namespace Overshoot;

/// <summary>One vehicle for each buggy part in the course. The driver's machine moves it, the host hands out the seats
/// and looks after it when it is empty. Its home is the part's record, which is all that is ever saved.
/// Driving is in Buggy.Drive.cs, the look and the camera in Buggy.View.cs.</summary>
public sealed partial class Buggy : Component, ICameraModifier, IScenePhysicsEvents
{
	[Sync( SyncFlags.FromHost )] public int PieceId { get; internal set; }
	[Sync( SyncFlags.FromHost )] public int Driver { get; internal set; } = -1;
	[Sync( SyncFlags.FromHost )] public int Passenger { get; internal set; } = -1;
	[Sync( SyncFlags.Interpolate )] public Vector3 Velocity { get; private set; }
	/// <summary>-1 right to 1 left.</summary>
	[Sync( SyncFlags.Interpolate )] public float Wheel { get; private set; }
	[Sync] public bool Airborne { get; private set; }

	/// <summary>Floor points of the two seats, in the buggy's own space.</summary>
	public static readonly Vector3 DriverSeat = new( 9, 0, 0 ), PassengerSeat = new( -26, 0, 6 );
	const float Reach = 230;

	readonly Rider[] seated = new Rider[2];
	Course course;

	static Course served;
	static Rider Local => Session.Current?.Local;
	int SeatOf( Rider rider ) => !rider.IsValid() ? -1 : rider.Slot == Driver ? 0 : rider.Slot == Passenger ? 1 : -1;
	bool Full => Driver >= 0 && Passenger >= 0;

	public static Buggy With( Rider rider ) => rider.IsValid() ? rider.Scene.GetAll<Buggy>().FirstOrDefault( b => b.SeatOf( rider ) >= 0 ) : null;

	/// <summary>World box for placement checks.</summary>
	public BBox Body => BBox.FromPositionAndSize( WorldPosition + Vector3.Up * 28, new Vector3( 96, 96, 56 ) );

	// ---- Host

	/// <summary>Host only. One vehicle for each buggy part in the course. Safe to call again when a solo world opens to friends.</summary>
	public static void StartHost( Session session )
	{
		if ( !session.IsValid() || !session.Host || session.Course == null ) return;
		if ( served != session.Course )
		{
			if ( served != null ) served.Applied -= Serve;
			served = session.Course;
			served.Applied += Serve;
		}
		foreach ( var piece in served.Pieces.Values.Where( p => p.Kind == PieceKind.Buggy ).ToArray() ) Create( session, piece );
		foreach ( var buggy in session.Scene.GetAll<Buggy>().ToArray() ) buggy.Share();
	}

	static void Serve( Change change )
	{
		var session = Session.Current;
		if ( !session.IsValid() || session.Course != served )
		{
			// That world is gone.
			if ( served != null ) served.Applied -= Serve;
			served = null;
			return;
		}
		if ( !session.Host || change == null ) return;
		foreach ( var piece in change.Removed )
			if ( piece.Kind == PieceKind.Buggy && served.Find( piece.Id ) == null )
				foreach ( var buggy in session.Scene.GetAll<Buggy>().Where( b => b.PieceId == piece.Id ).ToArray() ) buggy.GameObject.Destroy();
		foreach ( var piece in change.Added )
			if ( piece.Kind == PieceKind.Buggy ) Create( session, piece );
	}

	static void Create( Session session, Piece piece )
	{
		if ( session.Scene.GetAll<Buggy>().Any( b => b.PieceId == piece.Id ) ) return;
		using var scope = session.Scene.Push();
		var go = new GameObject( true, "Buggy" ) { NetworkMode = NetworkMode.Never };
		go.Tags.Add( "buggy" );
		go.WorldPosition = piece.Position;
		go.WorldRotation = Rotation.FromYaw( piece.Rotation.Yaw() );
		var buggy = go.AddComponent<Buggy>();
		buggy.PieceId = piece.Id;
		buggy.Share();
	}

	/// <summary>Put it on the network once there is one.</summary>
	void Share()
	{
		if ( !Networking.IsActive ) return;
		if ( !Network.Active )
		{
			GameObject.NetworkSpawn( new NetworkSpawnOptions
			{
				StartEnabled = true, Owner = Connection.Local, OwnerTransfer = OwnerTransfer.Fixed, OrphanedMode = NetworkOrphaned.Host
			} );
			return;
		}
		// The session may have shared it with the default options.
		Network.SetOwnerTransfer( OwnerTransfer.Fixed );
		Network.SetOrphanedMode( NetworkOrphaned.Host );
	}

	/// <summary>Host only. Free any seat held by a player who left.</summary>
	public static void Forget( int slot )
	{
		var scene = Session.Current?.Scene;
		if ( !scene.IsValid() || Networking.IsClient ) return;
		foreach ( var buggy in scene.GetAll<Buggy>().ToArray() ) buggy.Free( slot );
	}

	void Free( int slot )
	{
		if ( slot < 0 ) return;
		if ( Passenger == slot ) Passenger = -1;
		if ( Driver != slot ) return;
		Driver = -1;
		if ( Network.Active && Network.OwnerId != Connection.Local.Id ) Network.AssignOwnership( Connection.Local );
	}

	[Rpc.Host]
	void AskSeat()
	{
		if ( RiderOf( Rpc.Caller ) is { } rider ) Seat( rider );
	}

	[Rpc.Host]
	void AskLeave()
	{
		if ( RiderOf( Rpc.Caller ) is { } rider ) Free( rider.Slot );
	}

	Rider RiderOf( Connection caller ) =>
		caller == null || Networking.IsClient ? null : Scene.GetAll<Rider>().FirstOrDefault( r => r.Network.Active && r.Network.OwnerId == caller.Id );

	/// <summary>Host only. The driver's seat first, then the bed.</summary>
	void Seat( Rider rider )
	{
		if ( Full || !rider.IsValid() || rider.Vehicle.IsValid() ) return;
		// A little slack for how far a moving car travels while the request is on its way.
		if ( (rider.WorldPosition - WorldPosition).Length > Reach + MathF.Min( 200, Velocity.Length * .3f ) ) return;
		if ( Driver >= 0 )
		{
			Passenger = rider.Slot;
			return;
		}
		Driver = rider.Slot;
		var owner = rider.Network.Owner;
		if ( Network.Active && owner != null && owner.Id != Network.OwnerId ) Network.AssignOwnership( owner );
	}

	void Request( bool enter )
	{
		if ( Networking.IsClient )
		{
			if ( enter ) AskSeat();
			else AskLeave();
			return;
		}
		if ( enter ) Seat( Local );
		else Free( Local.Slot );
	}

	// ---- Seats, on every machine

	/// <summary>Follow the seat numbers. The rider's own body is switched off while seated, on every machine.</summary>
	void Seats()
	{
		for ( int i = 0; i < 2; i++ )
		{
			int slot = i == 0 ? Driver : Passenger;
			var now = slot < 0 ? null : seated[i].IsValid() && seated[i].Slot == slot ? seated[i] : Scene.GetAll<Rider>().FirstOrDefault( r => r.Slot == slot );
			if ( seated[i] != now )
			{
				var old = seated[i];
				seated[i] = now;
				if ( old.IsValid() && SeatOf( old ) < 0 ) Stand( old );
				if ( now.IsValid() && now == Local ) Board();
			}
			if ( now.IsValid() ) Hold( now, i );
		}
	}

	void Hold( Rider rider, int seat )
	{
		var pc = rider.Controller;
		if ( !pc.IsValid() ) return;
		if ( pc.ColliderObject.IsValid() && pc.ColliderObject.Enabled ) pc.ColliderObject.Enabled = false;
		if ( pc.Body.IsValid() && pc.Body.MotionEnabled )
		{
			pc.Body.Velocity = Vector3.Zero;
			pc.Body.MotionEnabled = false;
		}
		rider.WorldPosition = WorldTransform.PointToWorld( seat == 0 ? DriverSeat : PassengerSeat );
	}

	static void Wake( PlayerController pc )
	{
		if ( pc.ColliderObject.IsValid() ) pc.ColliderObject.Enabled = true;
		if ( pc.Body.IsValid() ) pc.Body.MotionEnabled = true;
	}

	void Stand( Rider rider )
	{
		var pc = rider.Controller;
		if ( !pc.IsValid() ) return;
		if ( rider == Local ) HidePilot();
		if ( rider.Vehicle.IsValid() ) return;
		Wake( pc );
		if ( rider == Local && !rider.IsProxy ) rider.Move?.Place( ExitPoint(), view.yaw, Velocity );
	}

	static readonly Vector3[] Exits =
	{
		new( 6, 47, 0 ), new( 6, -47, 0 ), new( -26, 47, 0 ), new( -26, -47, 0 ), new( -66, 0, 0 ), new( 66, 0, 0 ),
		new( -58, 52, 0 ), new( -58, -52, 0 ), new( 58, 52, 0 ), new( 58, -52, 0 ), new( 0, 0, 52 ), new( 0, 0, 90 )
	};

	/// <summary>Feet position with room to stand, next to the car. In the air there is no floor to look for.</summary>
	Vector3 ExitPoint()
	{
		var flat = Rotation.FromYaw( WorldRotation.Yaw() );
		var from = WorldPosition + Vector3.Up * 44;
		var size = new Vector3( 33, 33, 72 );
		Vector3? loose = null;
		foreach ( var exit in Exits )
		{
			var at = WorldPosition + flat * exit;
			if ( course != null && above && course.Ground.Solid( at ) ) at.z = MathF.Max( at.z, course.Ground.HeightAt( at ) + .5f );
			var way = Clear( Scene.Trace.Ray( from, at + Vector3.Up * 46 ) ).Run();
			if ( way.Hit || way.StartedSolid ) continue;
			var middle = at + Vector3.Up * 60;
			var floor = Clear( Scene.Trace.Box( size, middle, middle - Vector3.Up * 74 ) ).Run();
			if ( floor.StartedSolid ) continue;
			if ( floor.Hit && floor.Normal.z > .6f && !Airborne ) return floor.EndPosition - Vector3.Up * 35.9f;
			loose ??= floor.Hit ? floor.EndPosition - Vector3.Up * 35.9f : at + Vector3.Up * 4;
			if ( Airborne ) break;
		}
		return loose ?? WorldPosition + Vector3.Up * 60;
	}

	// ---- Lifetime

	protected override void OnStart()
	{
		Build();
		TryAddCollision();
		Watch();
		Place( WorldPosition, WorldRotation.Yaw(), false );
	}

	void Watch()
	{
		var now = Session.Current?.Course;
		if ( now == course ) return;
		if ( course != null ) course.Applied -= OnApplied;
		course = now;
		motion.Course = course;
		if ( course != null ) course.Applied += OnApplied;
	}

	protected override void OnDestroy()
	{
		if ( course != null ) course.Applied -= OnApplied;
		HidePilot();
		// The part was removed under them. They keep the speed and step out where they are.
		for ( int i = 0; i < 2; i++ )
		{
			var rider = seated[i];
			seated[i] = null;
			if ( !rider.IsValid() || !rider.Controller.IsValid() ) continue;
			Wake( rider.Controller );
			if ( rider == Local && !rider.IsProxy && course != null && Session.Current?.Course == course )
				rider.Move?.Place( ExitPoint(), view.yaw, Velocity );
		}
	}
}
