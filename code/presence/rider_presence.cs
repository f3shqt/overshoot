namespace Overshoot;

public sealed class RiderPresence : Component
{
	const float LookReachOnFoot = 5000;
	const float SharingInterval = .04f, GreetingDelay = .5f;
	const float MaxMessagesPerSecond = 30, MaxMessageBurst = 40;
	const float NoticeableMove = 1;

	public PresenceState State { get; private set; } = PresenceState.Nothing;
	public Rider Rider => rider.IsValid() ? rider : rider = GetComponent<Rider>();
	public Color Colour => SlotPaint.Of( Rider.IsValid() ? Rider.Slot : 0 );
	public float SecondsSinceMoved => sinceMoved;
	public string Doing => State.Doing;
	public string ShortName => PlayerNames.Shorten( Rider.DisplayName );

	readonly PresencePace pace = new();
	readonly Allowance incoming = new( MaxMessagesPerSecond, MaxMessageBurst );
	readonly HashSet<RiderPresence> greeted = new();
	Rider rider;
	PresenceView view;
	RealTimeSince sinceMoved;
	RealTimeUntil nextSharing, greetingDue;
	bool greetingPending, hasReceived;
	ushort sequence;

	protected override void OnUpdate()
	{
		if ( !Rider.IsValid() ) return;
		if ( IsProxy )
		{
			if ( !view.IsValid() ) view = PresenceView.Attach( this );
			return;
		}
		if ( !nextSharing ) return;
		nextSharing = SharingInterval;
		Share();
	}

	protected override void OnDestroy()
	{
		if ( view.IsValid() ) view.GameObject.Destroy();
	}

	void Share()
	{
		var others = Scene.GetAll<RiderPresence>().Where( other => other != this ).ToArray();
		if ( others.Length == 0 || !Networking.IsActive )
		{
			greeted.Clear();
			return;
		}
		GreetNewcomers( others );

		bool watchedFromAbove = others.Any( other => other.State.Overhead );
		State = HasSomethingToShow( watchedFromAbove ) ? Observe( Session.Current, Builder.Current ) : PresenceState.Nothing;
		var message = PresenceCodec.Encode( State );
		var send = pace.Next( message, RealTime.NowDouble );
		if ( send == PresenceSend.None ) return;
		sequence++;
		if ( send == PresenceSend.Motion ) Motion( sequence, message );
		else Final( sequence, message );
	}

	void GreetNewcomers( RiderPresence[] others )
	{
		greeted.IntersectWith( others );
		foreach ( var other in others )
			if ( greeted.Add( other ) )
			{
				greetingPending = true;
				greetingDue = GreetingDelay;
			}
		if ( !greetingPending || !greetingDue ) return;
		greetingPending = false;
		pace.RepeatFinal();
	}

	static bool HasSomethingToShow( bool watchedFromAbove )
	{
		var session = Session.Current;
		var builder = Builder.Current;
		bool ready = session.IsValid() && session.Course != null && session.Playing && session.Camera.IsValid() && builder.IsValid();
		return ready && (session.View.Overhead || builder.Building || watchedFromAbove);
	}

	static PresenceState Observe( Session session, Builder builder )
	{
		var aim = AimOf( session, builder );
		return new()
		{
			Camera = session.View.Overhead ? PoseOf( session.Camera ) : null,
			LookPoint = aim.Hit ? aim.Point : null,
			Hand = HandOf( builder ),
			Preview = PartsPreview.Of( builder.PreviewPieces ),
			HeldIds = builder.Held.Take( PresenceState.MaxParts ).ToArray(),
			Brush = builder.BrushCentre is Vector3 centre ? new BrushRing( centre, builder.BrushRadius ?? 0 ) : null
		};
	}

	static Aim AimOf( Session session, Builder builder )
	{
		var ray = session.View.Aim( session.Camera );
		float reach = session.View.Overhead ? session.View.Reach : LookReachOnFoot;
		return session.View.Overhead && builder.WorkHeight is float level
			? Aiming.OnPlane( session.Course, ray.Position, ray.Forward, reach, level )
			: Aiming.Cast( session.Course, ray.Position, ray.Forward, reach );
	}

	static OverheadPose PoseOf( CameraComponent camera )
	{
		var angles = camera.WorldRotation.Angles();
		return new( camera.WorldPosition, angles.yaw, angles.pitch );
	}

	static HandCode HandOf( Builder builder )
	{
		if ( builder.InHand is PieceKind kind ) return HandCode.Of( kind );
		if ( builder.Tool is GroundTool tool ) return HandCode.Of( tool );
		return builder.EditTool ? HandCode.Selecting : HandCode.Empty;
	}

	[Rpc.Broadcast( NetFlags.OwnerOnly | NetFlags.Unreliable )] void Motion( ushort number, byte[] data ) => Receive( number, data );
	[Rpc.Broadcast( NetFlags.OwnerOnly )] void Final( ushort number, byte[] data ) => Receive( number, data );

	void Receive( ushort number, byte[] data )
	{
		bool late = hasReceived && !PresencePace.IsNewer( number, sequence );
		if ( !IsProxy || late || !incoming.Take( RealTime.NowDouble ) ) return;
		if ( PresenceCodec.DecodeOrNull( data ) is not { } next ) return;
		hasReceived = true;
		sequence = number;
		if ( HasMoved( State, next ) ) sinceMoved = 0;
		State = next;
	}

	static bool HasMoved( PresenceState from, PresenceState to ) =>
		HasMoved( from.LookPoint, to.LookPoint ) || HasMoved( from.Camera?.Eye, to.Camera?.Eye )
		|| from.Hand != to.Hand || from.Preview.Count != to.Preview.Count;

	static bool HasMoved( Vector3? from, Vector3? to ) =>
		from is Vector3 start && to is Vector3 end ? (end - start).Length > NoticeableMove : from.HasValue != to.HasValue;
}
