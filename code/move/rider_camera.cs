namespace Overshoot;

public sealed class RiderCamera : Component, ICameraModifier
{
	const int AfterStockController = 10;
	const float WideningStartSpeed = 380, FullWideningSpeed = 1300, MaxWideningDegrees = 6, WideningPerSecond = 3.5f;
	const float SmoothingSeconds = .0075f, LongestSmoothedFrameSeconds = .1f, MaxSmoothedEyeStep = 48;
	const float EyeRoofClearance = 4;
	const float NoticeableHeight = .01f, NoticeableOffset = .001f;

	int ICameraModifier.CameraOrder => AfterStockController;

	Rider rider;
	bool hasPreviousHeight, wasCrouched;
	float previousTargetZ, halfSmoothedZ, displayedZ;
	float wideningShare;

	bool HasLocalRider => rider.IsValid() && !rider.IsProxy;

	public static RiderCamera Attach( Rider rider )
	{
		var cameraObject = new GameObject( true, "Rider camera" ) { NetworkMode = NetworkMode.Never };
		var riderCamera = cameraObject.AddComponent<RiderCamera>();
		riderCamera.rider = rider;
		return riderCamera;
	}

	public void SnapHeight() => hasPreviousHeight = false;

	protected override void OnUpdate()
	{
		if ( !HasLocalRider ) GameObject.Destroy();
	}

	void ICameraModifier.ModifyCamera( CameraComponent camera, ref CameraView view )
	{
		if ( !HasLocalRider || camera != Scene.Camera ) return;
		var stockController = rider.StockController;
		bool firstPerson = stockController.IsValid() && stockController.UseCameraControls && !stockController.ThirdPerson && stockController.Body.IsValid();
		if ( !firstPerson )
		{
			SnapHeight();
			wideningShare = 0;
			return;
		}
		SmoothCrouch( stockController, camera, ref view );
		WidenWithSpeed( stockController, camera, ref view );
	}

	void WidenWithSpeed( PlayerController stockController, CameraComponent camera, ref CameraView view )
	{
		float speed = stockController.Body.Velocity.WithZ( 0 ).Length;
		float targetShare = Easing.SmoothStep( WideningStartSpeed, FullWideningSpeed, speed );
		wideningShare = Easing.Mix( wideningShare, targetShare, Easing.ShareCovered( WideningPerSecond, Time.Delta ) );
		if ( wideningShare > NoticeableOffset ) camera.FieldOfView = view.FieldOfView += wideningShare * MaxWideningDegrees;
	}

	void SmoothCrouch( PlayerController stockController, CameraComponent camera, ref CameraView view )
	{
		float targetZ = view.Position.z;
		float targetStep = targetZ - previousTargetZ;
		bool crouched = IsCrouched( stockController );
		bool stillSmoothing = crouched || wasCrouched || MathF.Abs( displayedZ - previousTargetZ ) > NoticeableHeight;
		bool continuous = hasPreviousHeight && Time.Delta is > 0 and <= LongestSmoothedFrameSeconds
			&& MathF.Abs( targetStep ) <= MaxSmoothedEyeStep * HeightScale( stockController );
		previousTargetZ = targetZ;
		wasCrouched = crouched;
		if ( !stillSmoothing || !continuous )
		{
			hasPreviousHeight = true;
			displayedZ = halfSmoothedZ = targetZ;
			return;
		}

		float jumpStep = JumpStep( stockController, targetStep );
		float blend = Time.Delta / (Time.Delta + SmoothingSeconds);
		float highestZ = MathF.Max( targetZ, HighestEyeUnderRoof( stockController ) );
		float smoothedOnceZ = Easing.Mix( halfSmoothedZ + jumpStep, targetZ, blend );
		float smoothedTwiceZ = Easing.Mix( displayedZ + jumpStep, smoothedOnceZ, blend );
		halfSmoothedZ = MathF.Min( smoothedOnceZ, highestZ );
		displayedZ = MathF.Min( smoothedTwiceZ, highestZ );
		if ( MathF.Abs( targetZ - displayedZ ) < NoticeableOffset ) return;
		// Building tools aim from the camera itself, so it has to move along with the view.
		camera.WorldPosition = view.Position = view.Position.WithZ( displayedZ );
	}

	static float HeightScale( PlayerController stockController ) => MathF.Abs( stockController.WorldScale.z );

	static bool IsCrouched( PlayerController stockController )
	{
		float standingEyeHeight = (stockController.BodyHeight - stockController.EyeDistanceFromTop) * HeightScale( stockController );
		float eyeHeight = stockController.EyePosition.z - stockController.WorldPosition.z;
		return stockController.IsOnGround && (stockController.IsDucking || eyeHeight < standingEyeHeight - NoticeableHeight);
	}

	static float JumpStep( PlayerController stockController, float targetStep )
	{
		if ( stockController.IsOnGround ) return 0;
		return Math.Clamp( stockController.Body.Velocity.z * Time.Delta, MathF.Min( 0, targetStep ), MathF.Max( 0, targetStep ) );
	}

	static float HighestEyeUnderRoof( PlayerController stockController ) =>
		stockController.WorldPosition.z + (stockController.CurrentHeight - EyeRoofClearance) * HeightScale( stockController ) + MathF.Max( 0, stockController.Headroom );
}
