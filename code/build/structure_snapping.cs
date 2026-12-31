namespace Overshoot;

/// <summary>Snaps a structure to the ground or to the structure aimed at, its host. A side is a quarter in the part's own axes.
/// The front of a ramp is its high end. A banked turn is entered at the back and left on the left.</summary>
internal sealed class StructureSnapping
{
	const int Front = 0, Left = 1, Back = 2, Right = 3;
	const float FlatNormal = .5f, SquareNormal = .9f;
	const float RoundingSlack = .01f, GridLineSlack = .001f;
	const float CentreTieBreak = .001f;
	const float AllowedDirt = 2;
	const int MaxRunLength = 32;
	const float OccupiedSearchRadius = 1, OccupiedTolerance = .1f;

	readonly record struct Edge( Vector3 Middle, float Width );

	readonly Course course;
	readonly Aim aim;
	readonly IReadOnlySet<int> ignoredIds;
	readonly PieceInfo info;
	readonly int quarterTurns, facing;
	readonly Piece host;
	readonly int hostQuarter;
	readonly Vector3 localAim, localNormal;

	bool IsTurn => info.Kind == PieceKind.BankedTurn;
	bool IsBox => !IsSloped( info ) && !IsTurn;
	int WithHost => hostQuarter + quarterTurns;

	StructureSnapping( Course course, Aim aim, Hand hand, IReadOnlySet<int> ignoredIds, Piece host, int hostQuarter )
	{
		this.course = course;
		this.aim = aim;
		this.ignoredIds = ignoredIds;
		this.host = host;
		this.hostQuarter = hostQuarter;
		info = PieceInfo.Of( hand.Kind );
		quarterTurns = hand.QuarterTurns;
		facing = FacingOf( hand );
		localAim = Placing.TurnByQuarters( aim.Point - host.Position, -hostQuarter );
		localNormal = Placing.TurnByQuarters( aim.Normal, -hostQuarter );
	}

	public static Piece Snap( Course course, Aim aim, Hand hand, IReadOnlySet<int> ignoredIds )
	{
		var info = PieceInfo.Of( hand.Kind );
		if ( aim.PieceId == 0 || course.Find( aim.PieceId ) is not Piece host ) return SnapToGround( course.Ground, aim, info, FacingOf( hand ) );
		int hostQuarter = Placing.QuarterOf( host.Rotation );
		bool hostOnGrid = hostQuarter >= 0 && host.Info.IsStructure;
		if ( !hostOnGrid ) return SnapToSurface( aim, info, FacingOf( hand ), Vector3.Zero );
		return new StructureSnapping( course, aim, hand, ignoredIds, host, hostQuarter ).SnapToHost();
	}

	static int FacingOf( Hand hand ) => Placing.WrapQuarter( hand.Facing + hand.QuarterTurns );

	static Piece Build( PieceInfo info, Vector3 position, int quarter ) => new( Placing.RequestId( 0 ), info.Kind, position, Placing.QuarterRotation( quarter ) );

	static Piece SnapToGround( Ground ground, Aim aim, PieceInfo info, int facing )
	{
		var size = Placing.Footprint( info, facing );
		var position = new Vector3( Placing.SnapCentre( aim.Point.x, size.x ), Placing.SnapCentre( aim.Point.y, size.y ), 0 );
		return Build( info, position.WithZ( aim.OnWorkPlane ? aim.Point.z : GroundFit.BaseHeight( ground, info, position, facing ) ), facing );
	}

	static Piece SnapToSurface( Aim aim, PieceInfo info, int facing, Vector3 gridOffset )
	{
		var size = Placing.Footprint( info, facing );
		var point = aim.Point;
		var normal = aim.Normal;
		if ( MathF.Abs( normal.z ) < FlatNormal )
		{
			point += Placing.QuarterDirection( Placing.NearestQuarter( normal ) ) * (MathF.Abs( normal.x ) > MathF.Abs( normal.y ) ? size.x : size.y) / 2;
			point.z = MathF.Floor( point.z / Placing.Layer ) * Placing.Layer;
		}
		else if ( normal.z < 0 ) point.z -= info.Size.z;
		var position = new Vector3( Placing.SnapCentre( point.x, size.x, gridOffset.x ), Placing.SnapCentre( point.y, size.y, gridOffset.y ), point.z );
		return Build( info, position, facing );
	}

	Piece SnapToHost()
	{
		bool aimedAtUnderside = localNormal.z < -FlatNormal;
		if ( aimedAtUnderside ) return SnapToHostSurface();
		if ( host.Kind == PieceKind.BankedTurn ) return SnapToBankedTurn();
		return IsSloped( host.Info ) ? SnapToSlope() : SnapToBox();
	}

	Piece SnapToHostSurface() => SnapToSurface( aim, info, facing, GridOffsetOf( host ) );

	static Vector3 GridOffsetOf( Piece piece )
	{
		static float OffsetFromLine( float value ) => value - MathF.Floor( value / Placing.Grid + GridLineSlack ) * Placing.Grid;
		var corner = Solids.Bounds( piece ).Mins;
		return new( OffsetFromLine( corner.x ), OffsetFromLine( corner.y ), 0 );
	}

	Piece SnapToBankedTurn()
	{
		float DistanceTo( int side ) => (localAim - EdgeOf( host.Info, side ).Middle).Length;
		int end = DistanceTo( Left ) < DistanceTo( Back ) ? Left : Back;
		int away = WithHost + end;
		if ( IsTurn )
		{
			var turn = Join( end, end == Left ? away : away + 1 );
			return quarterTurns == 0 ? ExtendRun( turn, end ) : turn;
		}
		var next = Join( end, away );
		return IsBox && IsSunk( next ) ? next with { Position = next.Position.WithZ( host.Position.z ) } : next;
	}

	Piece SnapToSlope()
	{
		bool aimedAtTallSide = localNormal.x > SquareNormal, aimedAtFlank = MathF.Abs( localNormal.y ) > SquareNormal;
		bool aimedHigh = aimedAtTallSide || localAim.x > 0;
		bool belowHalfRise = aimedAtTallSide && localAim.z < host.Info.Rise / 2;
		int flank = aimedAtFlank ? (localNormal.y > 0 ? Left : Right) : localAim.y >= 0 ? Left : Right;

		bool sameSlope = IsSloped( info ) && IsBank( info ) == IsBank( host.Info );
		if ( sameSlope && IsBank( info ) ) return SnapBankToBank( flank, aimedAtFlank, aimedHigh );
		if ( sameSlope ) return SnapRampToRamp( flank, aimedAtFlank, aimedHigh, belowHalfRise );

		if ( aimedAtFlank ) return StackBeside( flank, IsTurn ? WithHost + flank : facing );
		if ( belowHalfRise && !IsTurn ) return StackBeside( Front, facing );
		var top = Join( Front, IsBox ? facing : WithHost );
		if ( aimedHigh ) return top;
		var foot = Join( Back, IsTurn ? WithHost + Right : IsBox ? facing : WithHost );
		return IsSunk( foot ) ? top : foot;
	}

	Piece SnapBankToBank( int flank, bool aimedAtFlank, bool aimedHigh )
	{
		if ( quarterTurns == 0 ) return ExtendFlank( flank );
		bool faceToFace = !Placing.IsSideways( quarterTurns ) && !aimedAtFlank;
		return Join( faceToFace ? aimedHigh ? Front : Back : flank, WithHost );
	}

	Piece SnapRampToRamp( int flank, bool aimedAtFlank, bool aimedHigh, bool belowHalfRise )
	{
		Piece Continue( int side ) => quarterTurns == 0 ? ExtendRun( Join( side, WithHost ), side ) : Join( side, WithHost );
		if ( aimedAtFlank ) return quarterTurns == 0 ? ExtendFlank( flank ) : Join( flank, WithHost );
		if ( belowHalfRise ) return StackBeside( Front, WithHost );
		if ( aimedHigh ) return Continue( Front );
		var down = Continue( Back );
		return IsSunk( down ) ? Continue( Front ) : down;
	}

	Piece SnapToBox()
	{
		bool aimedAtTop = localNormal.z > FlatNormal;
		if ( aimedAtTop ) return SnapToHostSurface();
		int side = Placing.NearestQuarter( localNormal );
		int outward = hostQuarter + side;
		if ( IsTurn ) return Join( side, outward + quarterTurns );
		bool squareToWall = !Placing.IsSideways( facing - outward );
		if ( IsSloped( info ) && squareToWall && localAim.z > host.Info.Size.z / 2 )
		{
			var flush = Join( side, facing );
			if ( flush.Position.z >= course.Ground.HeightAt( flush.Position ) - AllowedDirt ) return flush;
		}
		return StackBeside( side, facing );
	}

	Piece Join( int side, int quarter ) => Join( host, hostQuarter, side, info, quarter, aim.Point );

	Piece StackBeside( int side, int quarter )
	{
		var joined = Join( side, quarter );
		float step = MathF.Min( Placing.Grid, MathF.Max( Placing.Layer, info.Size.z ) );
		float height = MathF.Max( 0, MathF.Floor( (aim.Point.z - host.Position.z + RoundingSlack) / step ) * step );
		return joined with { Position = joined.Position.WithZ( host.Position.z + height ) };
	}

	Piece ExtendFlank( int flank ) =>
		ExtendRun( Join( host, hostQuarter, flank, info, WithHost, aim.Point, alignFeet: true ), flank, alignFeet: true );

	Piece ExtendRun( Piece next, int side, bool alignFeet = false )
	{
		for ( int i = 0; i < MaxRunLength; i++ )
		{
			int quarter = Placing.QuarterOf( next.Rotation );
			var occupant = Placing.FindSameKindAt( course, next, OccupiedSearchRadius, OccupiedTolerance,
				other => Placing.QuarterOf( other.Rotation ) == quarter && !ignoredIds.Ignores( other ) );
			if ( occupant is not Piece last ) return next;
			int nextQuarter = !IsTurn ? quarter : side == Left ? quarter + 1 : quarter - 1;
			var edge = last.Position + Placing.TurnByQuarters( EdgeOf( info, side, alignFeet ).Middle, quarter );
			next = Join( last, quarter, side, info, nextQuarter, edge, alignFeet );
		}
		return next;
	}

	bool IsSunk( Piece piece ) => IsSunk( course, piece );
	internal static bool IsSunk( Course course, Piece piece ) => course.FindProblem( Placing.Request( new[] { piece } ) ) is ChangeRules.UnderGround or ChangeRules.TooLow;

	static bool IsSloped( PieceInfo info ) => info.Rise > 0;
	internal static bool IsBank( PieceInfo info ) => info.Rise > info.Size.x;

	static Piece Join( Piece host, int hostQuarter, int side, PieceInfo info, int quarter, Vector3 aimed, bool alignFeet = false )
	{
		int outward = hostQuarter + side;
		var hostEdge = EdgeOf( host.Info, side, alignFeet );
		var ownEdge = EdgeOf( info, Placing.WrapQuarter( outward + 2 - quarter ), alignFeet );
		var middle = host.Position + Placing.TurnByQuarters( hostEdge.Middle, hostQuarter );
		var along = Placing.QuarterDirection( outward + 1 );
		float slide = alignFeet ? 0 : SlideAlongEdge( hostEdge.Width, ownEdge.Width, Vector3.Dot( aimed - middle, along ) );
		return Build( info, middle + along * slide - Placing.TurnByQuarters( ownEdge.Middle, quarter ), quarter );
	}

	static float SlideAlongEdge( float hostWidth, float ownWidth, float aimed )
	{
		float room = MathF.Abs( hostWidth - ownWidth ) / 2, offGrid = room % Placing.Grid;
		if ( ownWidth < hostWidth ) return Math.Clamp( MathF.Round( (aimed - offGrid) / Placing.Grid ) * Placing.Grid + offGrid, -room, room );
		bool centredOnGrid = offGrid < 1;
		return centredOnGrid ? 0 : MathF.Sign( aimed + CentreTieBreak ) * offGrid;
	}

	static Edge EdgeOf( PieceInfo info, int side, bool alignFeet = false )
	{
		if ( info.Kind == PieceKind.BankedTurn ) return BankedTurnEdge( info, side );
		return IsSloped( info ) ? SlopeEdge( info, side, alignFeet ) : BoxEdge( info, side );
	}

	static Edge BankedTurnEdge( PieceInfo info, int side )
	{
		const float LaneMiddle = (BankedTurn.Inner + BankedTurn.Outer) / 2, LaneWidth = BankedTurn.Outer - BankedTurn.Inner;
		float halfLength = info.Size.x / 2, halfWidth = info.Size.y / 2;
		return side switch
		{
			Back => new( new( -halfLength, halfWidth - LaneMiddle, 0 ), LaneWidth ),
			Left => new( new( LaneMiddle - halfLength, halfWidth, 0 ), LaneWidth ),
			Front => new( new( halfLength, 0, 0 ), info.Size.y ),
			_ => new( new( 0, -halfWidth, 0 ), info.Size.x )
		};
	}

	static Edge SlopeEdge( PieceInfo info, int side, bool alignFeet )
	{
		float halfLength = info.Size.x / 2, halfWidth = info.Size.y / 2;
		return side switch
		{
			Front => new( new( halfLength, 0, info.Rise ), info.Size.y ),
			Back => new( new( -halfLength, 0, 0 ), info.Size.y ),
			_ => new( new( alignFeet ? -halfLength : 0, side == Left ? halfWidth : -halfWidth, 0 ), info.Size.x )
		};
	}

	static Edge BoxEdge( PieceInfo info, int side )
	{
		var outward = Placing.QuarterDirection( side );
		return new( new( outward.x * (info.Size.x / 2), outward.y * (info.Size.y / 2), info.Size.z ), Placing.IsSideways( side ) ? info.Size.x : info.Size.y );
	}
}
