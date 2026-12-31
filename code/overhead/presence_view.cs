namespace Overshoot;

public sealed partial class PresenceView : Component
{
	const float StillSecondsBeforeFading = 20, FadeSeconds = 1.5f;
	const float MinStrokeWidth = .8f, StrokePixels = 3, DesignScreenHeight = 1080;

	public RiderPresence Source { get; private set; }

	Session session;
	Color colour;
	float presence;

	Vector3 MyEye => session.Camera.WorldPosition;

	public static PresenceView Attach( RiderPresence source )
	{
		var viewObject = new GameObject( true, "Friend" ) { NetworkMode = NetworkMode.Never };
		var view = viewObject.AddComponent<PresenceView>();
		view.Source = source;
		return view;
	}

	protected override void OnUpdate()
	{
		if ( !Source.IsValid() || !Source.Rider.IsValid() )
		{
			GameObject.Destroy();
			return;
		}
		FollowSession();
		if ( !session.IsValid() || !session.Camera.IsValid() || session.Course == null ) return;
		var state = Source.State;
		colour = Source.Colour;
		presence = Math.Clamp( 1 - (Source.SecondsSinceMoved - StillSecondsBeforeFading) / FadeSeconds, 0, 1 );

		UpdatePreview( state.Preview );
		UpdateHeldOutlines( state.HeldIds );
		UpdateBrush( state.Brush );
		UpdateDrone( state.Camera );
		UpdatePointer( state );
		UpdateFlashes();
	}

	protected override void OnDestroy()
	{
		if ( session.IsValid() ) session.Committed -= FlashAddedParts;
		DestroyHeldOutlines();
	}

	void FollowSession()
	{
		var current = Session.Current;
		if ( current == session ) return;
		if ( session.IsValid() ) session.Committed -= FlashAddedParts;
		session = current;
		if ( session.IsValid() ) session.Committed += FlashAddedParts;
	}

	float StrokeWidthAt( Vector3 point ) => MathF.Max( MinStrokeWidth, StrokePixels * PixelSizeAt( point ) );

	float PixelSizeAt( Vector3 point )
	{
		float distance = (point - MyEye).Length;
		float fieldOfView = Math.Clamp( session.Camera.FieldOfView, 5, 120 );
		return 2 * distance * MathF.Tan( fieldOfView * MathF.PI / 360 ) / DesignScreenHeight;
	}
}
