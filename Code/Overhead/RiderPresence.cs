namespace Overshoot;

/// <summary>On every networked rider. Shares where this player looks and what they are about to build. The owner
/// writes it, everyone else draws it with a <see cref="PresenceView"/>.</summary>
public sealed class RiderPresence : Component
{
	const float LookReach = 5000;
	static readonly Color[] Colours =
	{
		new Color32( 255, 183, 54, 255 ), new Color32( 61, 228, 255, 255 ), new Color32( 171, 237, 75, 255 ), new Color32( 255, 106, 153, 255 )
	};

	/// <summary>The same colours as the patches on the suits.</summary>
	public static Color ColourOf( int slot ) => Colours[(slot % 4 + 4) % 4];

	public PresenceState State { get; private set; } = PresenceState.Nothing;
	public Rider Rider => rider.IsValid() ? rider : rider = GetComponent<Rider>();
	public Color Colour => ColourOf( Rider.IsValid() ? Rider.Slot : 0 );
	/// <summary>Seconds since their view last changed.</summary>
	public float Still => sinceMoved;
	/// <summary>A few words for the friends list, or empty.</summary>
	public string Doing => Rider.IsValid() && Rider.Vehicle.IsValid() ? "Riding" : State.Doing;

	readonly PresencePace pace = new();
	// Twelve a second is what an honest sender uses.
	readonly Allowance incoming = new( 30, 40 );
	readonly HashSet<RiderPresence> known = new();
	Rider rider;
	PresenceView view;
	RealTimeSince sinceMoved;
	RealTimeUntil nextLook, greet;
	bool greeting, heard;
	ushort sequence;

	protected override void OnUpdate()
	{
		if ( !Rider.IsValid() ) return;
		if ( IsProxy )
		{
			if ( !view.IsValid() ) view = PresenceView.Attach( this );
			return;
		}
		if ( !nextLook ) return;
		nextLook = .04f;
		Share();
	}

	protected override void OnDestroy()
	{
		if ( view.IsValid() ) view.GameObject.Destroy();
	}

	// ---- the owner's side

	void Share()
	{
		var others = Scene.GetAll<RiderPresence>().Where( p => p != this ).ToArray();
		// Alone, nothing is worked out and nothing is sent.
		if ( others.Length == 0 || !Networking.IsActive ) { known.Clear(); return; }
		known.IntersectWith( others );
		foreach ( var other in others )
			if ( known.Add( other ) ) { greeting = true; greet = .5f; }
		if ( greeting && greet ) { greeting = false; pace.Again(); }

		State = Look( others.Any( o => o.State.Overhead ) );
		var body = State.Encode();
		var send = pace.Next( body, RealTime.NowDouble );
		if ( send == PresenceSend.None ) return;
		sequence++;
		if ( send == PresenceSend.Motion ) Motion( sequence, body );
		else Final( sequence, body );
	}

	/// <summary>What is true right now. On foot with empty hands there is only something to tell when a friend is looking from above.</summary>
	PresenceState Look( bool watched )
	{
		var session = Session.Current;
		var builder = Builder.Current;
		if ( !session.IsValid() || session.Course == null || !session.Playing || !session.Camera.IsValid() || !builder.IsValid() || Rider.Vehicle.IsValid() ) return PresenceState.Nothing;
		bool overhead = BuildView.Overhead;
		if ( !overhead && !builder.Building && !watched ) return PresenceState.Nothing;

		var ray = BuildView.Aim( session.Camera );
		float reach = overhead ? BuildView.Reach : LookReach;
		var aim = overhead && builder.WorkHeight is float level
			? Aiming.OnPlane( session.Course, ray.Position, ray.Forward, reach, level )
			: Aiming.Cast( session.Course, ray.Position, ray.Forward, reach );
		var (parts, bulk, count) = PresenceState.Pack( builder.PreviewPieces );
		var angles = session.Camera.WorldRotation.Angles();
		byte hand = builder.InHand is PieceKind kind ? (byte)(kind + 1) : builder.Tool is GroundTool tool ? (byte)(PresenceState.Brush + (int)tool)
			: builder.EditTool ? PresenceState.Select : PresenceState.Empty;
		return new()
		{
			Overhead = overhead, Eye = session.Camera.WorldPosition, Yaw = angles.yaw, Pitch = angles.pitch, Look = aim.Hit ? aim.Point : null,
			Hand = hand, Parts = parts, Bulk = bulk, Count = count, Held = builder.Held.Take( PresenceState.MaxParts ).ToArray(),
			Ring = builder.BrushCentre, Radius = builder.BrushRadius ?? 0
		};
	}

	// ---- the friends' side

	[Rpc.Broadcast( NetFlags.OwnerOnly | NetFlags.Unreliable )] void Motion( ushort number, byte[] data ) => Receive( number, data );
	[Rpc.Broadcast( NetFlags.OwnerOnly )] void Final( ushort number, byte[] data ) => Receive( number, data );

	void Receive( ushort number, byte[] data )
	{
		if ( !IsProxy || heard && !PresencePace.Newer( number, sequence ) || !incoming.Take( RealTime.NowDouble ) ) return;
		if ( PresenceState.Decode( data ) is not { } next ) return;
		heard = true;
		sequence = number;
		bool moved = next.Look is Vector3 a != State.Look is Vector3 b || next.Look is Vector3 c && State.Look is Vector3 d && (c - d).Length > 1
			|| next.Overhead != State.Overhead || (next.Eye - State.Eye).Length > 1 || next.Hand != State.Hand || next.Count != State.Count;
		if ( moved ) sinceMoved = 0;
		State = next;
	}
}
