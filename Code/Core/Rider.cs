namespace Overshoot;

/// <summary>One networked player. The owner moves it. Other systems are separate components on the same object.</summary>
public sealed class Rider : Component
{
	[Sync( SyncFlags.FromHost )] public int Slot { get; internal set; }
	public PlayerController Controller => controller.IsValid() ? controller : controller = GetComponent<PlayerController>();
	public RiderMove Move => GetComponent<RiderMove>();
	/// <summary>The buggy this rider sits in, as driver or passenger.</summary>
	public Buggy Vehicle => Buggy.With( this );
	public string DisplayName => Network.Owner?.DisplayName ?? "Player";
	/// <summary>Local rider only. What the camera points at within reach, refreshed every frame.</summary>
	public GameObject AimObject { get; private set; }
	public int AimPiece { get; private set; }
	public const float UseReach = 170;
	PlayerController controller;

	/// <summary>World box of the standing or crouched body.</summary>
	public BBox Body
	{
		get
		{
			// The engine calls it a radius, but it is the full width of the box.
			float r = Controller.BodyRadius / 2, h = Controller.CurrentHeight;
			var p = WorldPosition;
			return new BBox( new Vector3( p.x - r, p.y - r, p.z ), new Vector3( p.x + r, p.y + r, p.z + h ) );
		}
	}

	protected override void OnStart() => Session.Current?.Bind( this );

	protected override void OnUpdate()
	{
		var session = Session.Current;
		if ( IsProxy || !session.IsValid() || !Controller.IsValid() ) return;
		bool riding = Vehicle.IsValid();
		bool walking = session.Control && !riding && !BuildView.Overhead;
		Controller.UseInputControls = walking;
		Controller.UseLookControls = walking;
		if ( !walking ) Controller.WishVelocity = Vector3.Zero;
		AimObject = null;
		AimPiece = 0;
		var camera = Scene.Camera;
		if ( !walking || !camera.IsValid() ) return;
		var hit = Scene.Trace.Ray( camera.WorldPosition, camera.WorldPosition + camera.WorldRotation.Forward * UseReach )
			.IgnoreGameObjectHierarchy( GameObject ).HitTriggers().Run();
		if ( !hit.Hit || !hit.GameObject.IsValid() ) return;
		AimObject = hit.GameObject;
		AimPiece = CourseView.PieceOf( hit.GameObject );
	}
}
