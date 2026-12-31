namespace Overshoot;

internal static class PadSnapping
{
	const float LevelNormalZ = .985f, OverhangNormalZ = -.3f, WallNormalZ = .3f, RampNormalZ = .7f;
	const float DownhillLook = -.1f;
	const float FaceFitTolerance = .1f;

	const float StripSearchRadius = 140, MaxStripGap = 34, MinStripAlignment = .64f;
	const int MaxRunLength = 64;
	const float OccupiedSearchRadius = 2, OccupiedTolerance = 12;

	const float SurfaceSearchHeight = 60;
	const float SameSurfaceHeight = 1, SameSurfaceAlignment = .998f;
	const float MaxFoldOverlap = 1.4f, FoldStep = 5;
	const int MaxFoldSteps = 12;

	const float WallSearchRadius = 80, FloorNormalZ = .5f, MaxDepthBehindWall = 40, MinWallHeight = 50;

	readonly record struct FaceAxis( Vector3 Direction, float Low, float High )
	{
		public static FaceAxis On( Piece piece, HullFace face, Vector3 direction )
		{
			var (low, high) = face.SpanAlong( piece.Rotation.Inverse * direction );
			return new( direction, low, high );
		}
	}

	public static Spot Snap( Course course, Aim aim, Hand hand, IReadOnlySet<int> ignoredIds )
	{
		if ( hand.Kind == PieceKind.BoostStrip && ContinueStrip( course, aim, hand, ignoredIds ) is Spot continued ) return continued;
		if ( hand.Kind == PieceKind.Rebound ) aim = PreferNearbyWall( course, aim, ignoredIds );
		if ( aim.PieceId == 0 || course.Find( aim.PieceId ) is not Piece host ) return new( SnapToGround( course.Ground, aim, hand ) );
		bool hasFlatFace = host.Kind != PieceKind.BankedTurn && aim.Face != null;
		var position = hasFlatFace ? SnapToFace( aim, hand, host ) : aim.Point;
		return new( new Piece( Placing.RequestId( 0 ), hand.Kind, position, Pose( aim.Normal, hand ), host.Id ) );
	}

	public static Vector3 SuggestedForward( Vector3 normal, int facing )
	{
		var look = Placing.QuarterDirection( facing );
		if ( MathF.Abs( normal.z ) > LevelNormalZ || normal.z < OverhangNormalZ ) return ProjectOntoPlane( look, normal );
		var uphill = ProjectOntoPlane( Vector3.Up, normal );
		if ( normal.z < WallNormalZ ) return uphill;
		float climb = Vector3.Dot( look, uphill );
		// Along a surf bank is as useful as up it. On a ramp the slope always wins.
		if ( normal.z < RampNormalZ )
		{
			var along = Vector3.Cross( normal, uphill ).Normal;
			float sideways = Vector3.Dot( look, along );
			if ( MathF.Abs( sideways ) > MathF.Abs( climb ) ) return along * MathF.Sign( sideways );
		}
		return climb < DownhillLook ? -uphill : uphill;
	}

	public static Spot NextAlongSurface( Course course, Piece last, Vector3 localStep, IReadOnlySet<int> ignoredIds = null )
	{
		bool IsSurface( Piece piece ) => piece.Info.IsStructure && !ignoredIds.Ignores( piece );
		var up = last.Rotation.Up;
		var step = last.Rotation * localStep;
		var next = last with { Id = Placing.RequestId( 0 ), Position = last.Position + step, Mount = 0 };
		var above = next.Position + up * SurfaceSearchHeight;
		if ( Aiming.IsInsidePiece( course, above, IsSurface ) ) return new( next, "Too steep to join" );
		var surface = Aiming.Cast( course, above, -up, SurfaceSearchHeight * 2, IsSurface );
		if ( !surface.Hit ) return new( next, "Nothing to fix it to" );
		next = next with { Mount = surface.PieceId };
		bool sameSurface = MathF.Abs( surface.Distance - SurfaceSearchHeight ) < SameSurfaceHeight && Vector3.Dot( surface.Normal, up ) > SameSurfaceAlignment;
		if ( sameSurface ) return new( next );
		var forward = ProjectOntoPlane( last.Rotation.Forward, surface.Normal );
		return new( MoveClearOf( last, next with { Position = surface.Point, Rotation = Rotation.LookAt( forward, surface.Normal ).Normal }, ProjectOntoPlane( step, surface.Normal ) ) );
	}

	static Piece MoveClearOf( Piece last, Piece next, Vector3 direction )
	{
		for ( int i = 0; i < MaxFoldSteps && Solids.Overlap( next, last, MaxFoldOverlap ); i++ )
			next = next with { Position = next.Position + direction * FoldStep };
		return next;
	}

	static Vector3 ProjectOntoPlane( Vector3 vector, Vector3 normal ) => (vector - normal * Vector3.Dot( vector, normal )).Normal;

	static Rotation Pose( Vector3 normal, Hand hand )
	{
		var pose = Rotation.LookAt( SuggestedForward( normal, hand.Facing ), normal );
		if ( hand.FineTurns != 0 ) pose = Rotation.FromAxis( normal, hand.FineTurns * Placing.FineTurnDegrees ) * pose;
		return pose.Normal;
	}

	static Piece SnapToGround( Ground ground, Aim aim, Hand hand )
	{
		var position = new Vector3( Placing.SnapToLayer( aim.Point.x ), Placing.SnapToLayer( aim.Point.y ), 0 );
		if ( !ground.IsSolid( position ) ) position = aim.Point;
		position.z = ground.Sample( position.x, position.y, out var normal );
		return new Piece( Placing.RequestId( 0 ), hand.Kind, position, Pose( normal, hand ) );
	}

	static Vector3 SnapToFace( Aim aim, Hand hand, Piece host )
	{
		var normal = aim.Normal;
		var size = PieceInfo.Of( hand.Kind ).Size;
		var pose = Pose( normal, hand );
		var offset = aim.Point - host.Position;
		var lengthwise = MathF.Abs( normal.z ) > LevelNormalZ ? host.Rotation.Forward : ProjectOntoPlane( Vector3.Up, normal );
		var crosswise = Vector3.Cross( normal, lengthwise ).Normal;

		Vector3 OffsetAlong( Vector3 direction )
		{
			var axis = FaceAxis.On( host, aim.Face, direction );
			float middle = (axis.Low + axis.High) / 2;
			float halfPlate = MathF.Abs( Vector3.Dot( pose.Forward, direction ) ) * size.x / 2 + MathF.Abs( Vector3.Dot( pose.Left, direction ) ) * size.y / 2;
			float fromMiddle = Placing.SnapToLayer( Vector3.Dot( offset, direction ) - middle );
			float room = (axis.High - axis.Low) / 2 - halfPlate;
			bool fitsOnFace = room >= -FaceFitTolerance;
			if ( fitsOnFace ) fromMiddle = Math.Clamp( fromMiddle, -MathF.Max( room, 0 ), MathF.Max( room, 0 ) );
			return direction * (middle + fromMiddle);
		}

		return host.Position + normal * aim.Face.Offset + OffsetAlong( lengthwise ) + OffsetAlong( crosswise );
	}

	static Spot? ContinueStrip( Course course, Aim aim, Hand hand, IReadOnlySet<int> ignoredIds )
	{
		if ( (StepFromAimedStrip( course, aim ) ?? StepFromNearbyStrip( course, aim, hand, ignoredIds )) is not (Piece last, Vector3 localStep) ) return null;
		for ( int i = 0; i < MaxRunLength; i++ )
		{
			var next = NextAlongSurface( course, last, localStep, ignoredIds );
			var occupant = Placing.FindSameKindAt( course, next.Piece, OccupiedSearchRadius, OccupiedTolerance, other => !ignoredIds.Ignores( other ) );
			if ( occupant is not Piece strip ) return next;
			last = strip;
		}
		return null;
	}

	static (Piece Strip, Vector3 LocalStep)? StepFromAimedStrip( Course course, Aim aim )
	{
		if ( aim.PieceId == 0 || course.Find( aim.PieceId ) is not Piece { Kind: PieceKind.BoostStrip } strip ) return null;
		var size = strip.Info.Size;
		var local = strip.Rotation.Inverse * (aim.Point - strip.Position);
		bool nearerToEnd = MathF.Abs( local.x ) / size.x >= MathF.Abs( local.y ) / size.y;
		var step = nearerToEnd ? new Vector3( local.x < 0 ? -size.x : size.x, 0, 0 ) : new Vector3( 0, local.y < 0 ? -size.y : size.y, 0 );
		return (strip, step);
	}

	static (Piece Strip, Vector3 LocalStep)? StepFromNearbyStrip( Course course, Aim aim, Hand hand, IReadOnlySet<int> ignoredIds )
	{
		var size = PieceInfo.Of( PieceKind.BoostStrip ).Size;
		var steps = new Vector3[] { new( size.x, 0, 0 ), new( -size.x, 0, 0 ), new( 0, size.y, 0 ), new( 0, -size.y, 0 ) };
		var forward = Pose( aim.Normal, hand ).Forward;
		(Piece, Vector3)? nearest = null;
		float nearestGap = MaxStripGap;
		foreach ( var strip in course.Near( aim.Point, StripSearchRadius ) )
		{
			if ( strip.Kind != PieceKind.BoostStrip || ignoredIds.Ignores( strip ) || MathF.Abs( Vector3.Dot( strip.Rotation.Forward, forward ) ) < MinStripAlignment ) continue;
			var local = strip.Rotation.Inverse * (aim.Point - strip.Position);
			foreach ( var step in steps )
			{
				float gap = (local - step).Length;
				if ( gap >= nearestGap ) continue;
				nearestGap = gap;
				nearest = (strip, step);
			}
		}
		return nearest;
	}

	static Aim PreferNearbyWall( Course course, Aim aim, IReadOnlySet<int> ignoredIds )
	{
		if ( aim.Normal.z < FloorNormalZ ) return aim;
		var nearest = aim;
		float nearestDistance = WallSearchRadius;
		foreach ( var piece in course.Near( aim.Point, WallSearchRadius ) )
		{
			if ( !piece.Info.IsStructure || piece.Kind == PieceKind.BankedTurn || ignoredIds.Ignores( piece ) ) continue;
			foreach ( var face in HullFace.ByHull( piece.Kind )[0] )
			{
				if ( AimAtWall( aim, piece, face ) is not Aim wall ) continue;
				float distance = (wall.Point - aim.Point).Length;
				if ( distance >= nearestDistance ) continue;
				nearestDistance = distance;
				nearest = wall;
			}
		}
		return nearest;
	}

	static Aim? AimAtWall( Aim aim, Piece piece, HullFace face )
	{
		var normal = piece.Rotation * face.Normal;
		bool isWall = MathF.Abs( normal.z ) <= WallNormalZ, facesEye = Vector3.Dot( aim.Eye - aim.Point, normal ) > 0;
		if ( !isWall || !facesEye ) return null;
		var offset = aim.Point - piece.Position;
		bool farBehind = Vector3.Dot( offset, normal ) - face.Offset < -MaxDepthBehindWall;
		if ( farBehind ) return null;
		var up = ProjectOntoPlane( Vector3.Up, normal );
		var height = FaceAxis.On( piece, face, up );
		var width = FaceAxis.On( piece, face, Vector3.Cross( normal, up ).Normal );
		if ( height.High - height.Low < MinWallHeight ) return null;

		Vector3 NearestAlong( FaceAxis axis ) => axis.Direction * Math.Clamp( Vector3.Dot( offset, axis.Direction ), axis.Low, axis.High );
		var point = piece.Position + normal * face.Offset + NearestAlong( height ) + NearestAlong( width );
		return aim with { Point = point, Normal = normal, PieceId = piece.Id, Face = face };
	}
}
