namespace Overshoot;

public sealed partial class RiderMovement
{
	readonly record struct Checkpoint( Vector3 Feet, Angles Look );

	const float ColliderSettleSeconds = .5f;
	const float SafeFootingIntervalSeconds = .25f, MinSafeGroundedSeconds = .3f, MinSafeNormalZ = .9f;
	const float SafeGroundAbove = 12, SafeGroundBelow = 14;
	const float MaxDepthAboveGround = 8, MinBurialDepth = .5f;

	static readonly Vector3[] SafeGroundCorners = { new( 20, 20, 0 ), new( 20, -20, 0 ), new( -20, 20, 0 ), new( -20, -20, 0 ) };

	Course watchedCourse;
	Checkpoint? runStart, lastSafeFooting;
	bool wasAboveGround = true;
	TimeSince sinceSafeFootingCheck;
	RealTimeUntil collidersSettled;

	Course Course => Session.Current?.Course;
	Footing Footing => Course is { } course ? new Footing( GameObject, course ) : null;

	bool HasFallen => Footing?.IsBelowFallLine( WorldPosition ) == true;
	bool IsUnderRaisedGround => !collidersSettled && wasAboveGround && Footing?.IsSunkIntoGround( WorldPosition, MinBurialDepth ) == true;
	bool IsInsideNewPiece => !collidersSettled && Course?.HasSolidPieceIn( BodyBox.Translate( WorldPosition ), 2 ) == true;
	bool NeedsRescue => HasFallen || IsUnderRaisedGround || IsInsideNewPiece;

	public void SetStart()
	{
		if ( !OwnsStockController || Footing is not { } footing ) return;
		Vector3? feet = stockController.IsOnGround ? WorldPosition : footing.FindRoomBelow( WorldPosition, 2, 300 );
		if ( feet is Vector3 start ) runStart = new( start, stockController.EyeAngles );
		Session.Current.Notify( feet.HasValue ? "Run start set" : "Stand somewhere first" );
	}

	public void Restart()
	{
		if ( !OwnsStockController || Footing is not { } footing ) return;
		if ( (runStart ?? lastSafeFooting) is { } checkpoint && footing.FindNear( checkpoint.Feet ) is Vector3 feet )
			Place( feet, checkpoint.Look );
		else
			Place( footing.FindNearOrOnTop( Course.Preset.SpawnFor( rider.Slot ) ), Course.Preset.SpawnYaw );
		ResetPeak();
	}

	public void Place( Vector3 feet, float yaw ) => Place( feet, new Angles( 0, yaw, 0 ) );

	void Place( Vector3 feet, Angles look )
	{
		if ( !OwnsStockController ) return;
		stockController.EyeAngles = look.WithRoll( 0 );
		MoveBody( feet, Vector3.Zero );
		if ( riderCamera.IsValid() ) riderCamera.SnapHeight();
	}

	void MoveBody( Vector3 feet, Vector3 velocity )
	{
		WorldPosition = feet;
		Transform.ClearInterpolation();
		if ( stockController.Body.IsValid() ) stockController.Body.Velocity = velocity;
		stockController.WishVelocity = Vector3.Zero;
		stockController.PreventGrounding( 0 );
		AllowCoyoteJump();
		thrownByPad = false;
		wasAboveGround = true;
		ForgetMotion();
	}

	void TrackSafeFooting()
	{
		if ( Footing is not { } footing ) return;
		var feet = WorldPosition;
		if ( collidersSettled ) wasAboveGround = !footing.IsSunkIntoGround( feet, MaxDepthAboveGround );
		if ( sinceSafeFootingCheck < SafeFootingIntervalSeconds || !IsSteadyOnLevelGround ) return;
		sinceSafeFootingCheck = 0;
		if ( footing.IsNearPad( feet ) || !IsAwayFromEdges( feet ) ) return;
		if ( footing.FindRoomBelow( feet, 6, 8 ) is Vector3 safeFeet )
			lastSafeFooting = new( safeFeet, stockController.EyeAngles.WithPitch( 0 ) );
	}

	bool IsSteadyOnLevelGround => stockController.IsOnGround && !stockController.GroundIsDynamic
		&& groundedSeconds >= MinSafeGroundedSeconds && stockController.GroundNormal.z >= MinSafeNormalZ;

	bool IsAwayFromEdges( Vector3 feet )
	{
		foreach ( var corner in SafeGroundCorners )
			if ( GameObject.GroundOffset( feet + corner, SafeGroundAbove, SafeGroundBelow ) is < -SafeGroundBelow or > SafeGroundAbove ) return false;
		return true;
	}

	void Rescue()
	{
		if ( HasFallen ) Restart();
		else if ( IsUnderRaisedGround ) LiftOntoGround();
		else MoveToFreeSpot( WorldPosition );
	}

	void LiftOntoGround()
	{
		var surface = WorldPosition.WithZ( Course.Ground.HeightAt( WorldPosition ) + 1 );
		var velocity = stockController.Body.Velocity;
		if ( Course.HasSolidPieceIn( BodyBox.Translate( surface ), 1.5f ) ) MoveToFreeSpot( surface );
		else MoveBody( surface, velocity.WithZ( MathF.Max( 0, velocity.z ) ) );
	}

	void MoveToFreeSpot( Vector3 point ) => MoveBody( Footing.FindNearOrOnTop( point ), Vector3.Zero );

	void WatchCurrentCourse()
	{
		if ( Course == watchedCourse ) return;
		StopWatchingCourse();
		watchedCourse = Course;
		if ( watchedCourse != null ) watchedCourse.Applied += OnCourseChanged;
		runStart = lastSafeFooting = null;
		wasAboveGround = true;
		ResetPeak();
		ForgetMotion();
	}

	void StopWatchingCourse()
	{
		if ( watchedCourse != null ) watchedCourse.Applied -= OnCourseChanged;
	}

	void OnCourseChanged( Change change )
	{
		bool addsColliders = change.Added.Length + change.Terrain.Length + change.ShownScenery.Length > 0;
		if ( addsColliders ) collidersSettled = ColliderSettleSeconds;
	}
}
