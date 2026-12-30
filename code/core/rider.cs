namespace Overshoot;

/// <summary>One networked player. The owner moves it. Other systems are separate components on the same object.</summary>
public sealed class Rider : Component
{
	[Sync( SyncFlags.FromHost )] public int Slot { get; internal set; }
	public PlayerController StockController => stockController.IsValid() ? stockController : stockController = GetComponent<PlayerController>();
	public RiderMovement Movement => GetComponent<RiderMovement>();
	public string DisplayName => Network.Owner?.DisplayName ?? "Player";
	/// <summary>Local rider only. The part the camera points at within reach, refreshed every frame. 0 for none.</summary>
	public int AimPiece { get; private set; }
	public const float UseReach = 170;
	PlayerController stockController;

	/// <summary>World box of the standing or crouched body.</summary>
	public BBox Body
	{
		get
		{
			// The engine calls it a radius, but it is the full width of the box.
			float r = StockController.BodyRadius / 2, h = StockController.CurrentHeight;
			var p = WorldPosition;
			return new BBox( new Vector3( p.x - r, p.y - r, p.z ), new Vector3( p.x + r, p.y + r, p.z + h ) );
		}
	}

	protected override void OnStart() => Session.Current?.Bind( this );

	protected override void OnUpdate()
	{
		var session = Session.Current;
		if ( IsProxy || !session.IsValid() || !StockController.IsValid() ) return;
		bool walking = session.Control && !BuildView.Overhead;
		StockController.UseInputControls = walking;
		StockController.UseLookControls = walking;
		if ( !walking ) StockController.WishVelocity = Vector3.Zero;
		AimPiece = 0;
		var camera = Scene.Camera;
		if ( !walking || !camera.IsValid() ) return;
		var hit = Scene.Trace.Ray( camera.WorldPosition, camera.WorldPosition + camera.WorldRotation.Forward * UseReach )
			.IgnoreGameObjectHierarchy( GameObject ).HitTriggers().Run();
		if ( !hit.Hit || !hit.GameObject.IsValid() ) return;
		AimPiece = CourseView.PieceOf( hit.GameObject );
	}
}
