namespace Overshoot;

public sealed class Rider : Component
{
	public const float UseReach = 170;

	[Sync( SyncFlags.FromHost )] public int Slot { get; internal set; }
	public PlayerController StockController => stockController.IsValid() ? stockController : stockController = GetComponent<PlayerController>();
	public RiderMovement Movement => GetComponent<RiderMovement>();
	public string DisplayName => Network.Owner?.DisplayName ?? "Player";
	public int AimedPieceId { get; private set; }

	PlayerController stockController;

	public BBox Body
	{
		get
		{
			// The engine calls it a radius, but it is the full width of the box.
			float halfWidth = StockController.BodyRadius / 2, height = StockController.CurrentHeight;
			var feet = WorldPosition;
			return new BBox( new Vector3( feet.x - halfWidth, feet.y - halfWidth, feet.z ), new Vector3( feet.x + halfWidth, feet.y + halfWidth, feet.z + height ) );
		}
	}

	protected override void OnStart() => Session.Current?.Bind( this );

	protected override void OnUpdate()
	{
		var session = Session.Current;
		if ( IsProxy || !session.IsValid() || !StockController.IsValid() ) return;
		bool onFoot = session.Control && !session.View.Overhead;
		StockController.UseInputControls = onFoot;
		StockController.UseLookControls = onFoot;
		if ( !onFoot ) StockController.WishVelocity = Vector3.Zero;
		AimedPieceId = onFoot ? FindPieceInReach() : 0;
	}

	int FindPieceInReach()
	{
		var camera = Scene.Camera;
		if ( !camera.IsValid() ) return 0;
		var hit = Scene.Trace.Ray( camera.WorldPosition, camera.WorldPosition + camera.WorldRotation.Forward * UseReach )
			.IgnoreGameObjectHierarchy( GameObject ).HitTriggers().Run();
		return hit.Hit && hit.GameObject.IsValid() ? CourseView.PieceOf( hit.GameObject ) : 0;
	}
}
