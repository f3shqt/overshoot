namespace Overshoot;

public readonly record struct CarriedPlacement( Piece[] Pieces, string Problem );

/// <summary>Moving, turning and copying sets of finished parts. Always worked out from the untouched originals,
/// so a set can be turned and stamped all day without drifting.</summary>
public static class Editing
{
	public const int MaxSelected = 256;

	const float ColumnHalfHeight = 20000;
	const float WallNormalZ = .5f;
	const float RoundingSlack = .01f, OnGridTolerance = .01f;
	const float BottomLayerHeight = Placing.Grid + 1;

	public static CarriedPlacement Place( Course course, IReadOnlyList<Piece> parts, Aim aim, Hand hand, IReadOnlySet<int> ignoredIds )
	{
		if ( FindRoot( parts ) is not Piece root ) return PlaceLooseSet( course, parts, aim, hand.QuarterTurns, ignoredIds );
		var spot = Placing.At( course, aim, hand with { Kind = root.Kind }, ignoredIds );
		var target = root with { Position = spot.Piece.Position, Rotation = spot.Piece.Rotation, Mount = root.Info.IsStructure ? root.Mount : spot.Piece.Mount };
		return new( CarryAlong( parts, root, target ), spot.Problem );
	}

	public static Piece? FindRoot( IReadOnlyList<Piece> parts )
	{
		var ids = IdsOf( parts );
		Piece? root = null;
		foreach ( var part in parts )
		{
			if ( IsMountedWithin( ids, part ) ) continue;
			if ( root != null ) return null;
			root = part;
		}
		return root;
	}

	public static Hand HandHolding( Piece piece )
	{
		var forward = piece.Rotation.Forward;
		int facing = Placing.NearestQuarter( forward );
		if ( piece.Info.IsStructure ) return new( piece.Kind, facing );
		if ( piece.Info.IsProp )
		{
			float yaw = DegreesOf( forward.y, forward.x ) - Placing.PropYawOffset( piece.Kind );
			return new( piece.Kind, FineTurns: FineTurnsIn( yaw ) );
		}
		var up = piece.Rotation.Up;
		var suggested = PadSnapping.SuggestedForward( up, facing );
		float turned = DegreesOf( Vector3.Dot( Vector3.Cross( suggested, forward ), up ), Vector3.Dot( suggested, forward ) );
		return new( piece.Kind, facing, FineTurns: FineTurnsIn( turned ) );
	}

	public static Change Move( IReadOnlyList<Piece> originals, IReadOnlyList<Piece> placed ) =>
		new() { Removed = originals.ToArray(), Added = placed.ToArray() };

	public static Change Copy( IReadOnlyList<Piece> placed )
	{
		var requestIds = new Dictionary<int, int>();
		for ( int i = 0; i < placed.Count; i++ ) requestIds[placed[i].Id] = Placing.RequestId( i );
		return new Change { Added = placed.Select( piece => piece with { Id = requestIds[piece.Id], Mount = requestIds.GetValueOrDefault( piece.Mount, piece.Mount ) } ).ToArray() };
	}

	public static Change Remove( Course course, IEnumerable<int> ids ) => new() { Removed = course.WithMounted( ids ).ToArray() };

	public static List<int> IdsInRectangle( Course course, Vector3 corner, Vector3 oppositeCorner )
	{
		var low = Vector3.Min( corner, oppositeCorner ).WithZ( -ColumnHalfHeight );
		var high = Vector3.Max( corner, oppositeCorner ).WithZ( ColumnHalfHeight );
		return course.Near( new BBox( low, high ) ).Select( piece => piece.Id ).Take( MaxSelected ).ToList();
	}

	public static bool WriteSameRecords( Change a, Change b ) => a.Removed.SequenceEqual( b.Removed ) && a.Added.SequenceEqual( b.Added ) &&
		a.Terrain.SequenceEqual( b.Terrain ) && a.HiddenScenery.SequenceEqual( b.HiddenScenery ) && a.ShownScenery.SequenceEqual( b.ShownScenery );

	static HashSet<int> IdsOf( IReadOnlyList<Piece> parts ) => parts.Select( part => part.Id ).ToHashSet();
	static bool IsMountedWithin( HashSet<int> ids, Piece part ) => part.IsMounted && ids.Contains( part.Mount );
	static float DegreesOf( float y, float x ) => MathF.Atan2( y, x ) * 180 / MathF.PI;
	static int FineTurnsIn( float degrees ) => (int)MathF.Round( degrees / Placing.FineTurnDegrees );

	static BBox BoundsOf( IReadOnlyList<Piece> parts )
	{
		var bounds = Solids.Bounds( parts[0] );
		foreach ( var part in parts )
		{
			var box = Solids.Bounds( part );
			bounds = new BBox( Vector3.Min( bounds.Mins, box.Mins ), Vector3.Max( bounds.Maxs, box.Maxs ) );
		}
		return bounds;
	}

	static Piece[] TurnAround( IReadOnlyList<Piece> parts, Vector3 pivot, int quarters )
	{
		quarters = Placing.WrapQuarter( quarters );
		if ( quarters == 0 ) return parts.ToArray();
		return parts.Select( part => part with { Position = pivot + Placing.TurnByQuarters( part.Position - pivot, quarters ), Rotation = TurnUpright( part.Rotation, quarters ) } ).ToArray();
	}

	static Rotation TurnUpright( Rotation rotation, int quarters )
	{
		int quarter = Placing.QuarterOf( rotation );
		return quarter >= 0 ? Placing.QuarterRotation( quarter + quarters ) : (Placing.QuarterRotation( quarters ) * rotation).Normal;
	}

	static Piece[] CarryAlong( IReadOnlyList<Piece> parts, Piece root, Piece target )
	{
		int rootQuarter = Placing.QuarterOf( root.Rotation ), targetQuarter = Placing.QuarterOf( target.Rotation );
		bool staysOnGrid = rootQuarter >= 0 && targetQuarter >= 0;
		var carried = staysOnGrid
			? TurnAround( parts, root.Position, targetQuarter - rootQuarter ).Select( part => part with { Position = part.Position - root.Position + target.Position } )
			: TurnFreely( parts, root, target );
		return carried.Select( part => part.Id == root.Id ? target : part ).ToArray();
	}

	static IEnumerable<Piece> TurnFreely( IReadOnlyList<Piece> parts, Piece root, Piece target )
	{
		var turn = target.Rotation * root.Rotation.Inverse;
		return parts.Select( part => part with { Position = target.Position + turn * (part.Position - root.Position), Rotation = (turn * part.Rotation).Normal } );
	}

	static CarriedPlacement PlaceLooseSet( Course course, IReadOnlyList<Piece> parts, Aim aim, int quarterTurns, IReadOnlySet<int> ignoredIds )
	{
		var structures = parts.Where( part => part.Info.IsStructure ).ToArray();
		var bounds = BoundsOf( structures.Length > 0 ? structures : parts );
		var pivot = ((bounds.Mins + bounds.Maxs) / 2).WithZ( bounds.Mins.z );
		var turned = TurnAround( parts, pivot, quarterTurns );
		var landing = SnapLooseSet( course, aim, bounds, quarterTurns );
		if ( aim.PieceId == 0 && !aim.OnWorkPlane && structures.Length > 0 )
			landing.z = BaseHeightOnGround( course.Ground, turned, bounds.Mins.z, (landing - pivot).WithZ( 0 ) );
		var shift = landing - pivot;
		return Remount( course, turned.Select( part => part with { Position = part.Position + shift } ).ToArray(), ignoredIds );
	}

	static Vector3 SnapLooseSet( Course course, Aim aim, BBox bounds, int quarterTurns )
	{
		var size = bounds.Maxs - bounds.Mins;
		if ( Placing.IsSideways( quarterTurns ) ) size = new( size.y, size.x, size.z );
		var landing = aim.Point;
		if ( MathF.Abs( aim.Normal.z ) < WallNormalZ )
		{
			bool wallFacesX = MathF.Abs( aim.Normal.x ) > MathF.Abs( aim.Normal.y );
			landing += wallFacesX ? new Vector3( MathF.Sign( aim.Normal.x ) * size.x / 2, 0, 0 ) : new Vector3( 0, MathF.Sign( aim.Normal.y ) * size.y / 2, 0 );
			float foot = aim.PieceId != 0 ? course.BoundsOf( aim.PieceId ).Mins.z : 0;
			landing.z = foot + MathF.Floor( (landing.z - foot + RoundingSlack) / Placing.Grid ) * Placing.Grid;
		}
		else if ( aim.Normal.z < 0 ) landing.z -= size.z;
		var gridOffset = GridOffset( bounds.Mins, quarterTurns );
		landing.x = Placing.SnapCentre( landing.x, size.x, gridOffset.x );
		landing.y = Placing.SnapCentre( landing.y, size.y, gridOffset.y );
		return landing;
	}

	/// <summary>A set that stands between grid lines keeps its place there, so its edges still meet everything else.</summary>
	static Vector2 GridOffset( Vector3 corner, int quarterTurns )
	{
		static float OffsetFromLine( float value ) => value - MathF.Round( value / Placing.Grid ) * Placing.Grid;
		float x = OffsetFromLine( corner.x ), y = OffsetFromLine( corner.y );
		bool onGrid = MathF.Abs( x ) < OnGridTolerance && MathF.Abs( y ) < OnGridTolerance;
		return onGrid || Placing.IsSideways( quarterTurns ) ? new( 0, 0 ) : new( x, y );
	}

	static float BaseHeightOnGround( Ground ground, IReadOnlyList<Piece> parts, float bottom, Vector3 shift )
	{
		float baseHeight = float.MinValue;
		foreach ( var part in parts )
		{
			bool inBottomLayer = part.Position.z <= bottom + BottomLayerHeight;
			if ( !part.Info.IsStructure || !inBottomLayer ) continue;
			float partBase = GroundFit.BaseHeight( ground, part.Info, part.Position + shift, Math.Max( 0, Placing.QuarterOf( part.Rotation ) ) );
			baseHeight = MathF.Max( baseHeight, partBase - (part.Position.z - bottom) );
		}
		return baseHeight;
	}

	static CarriedPlacement Remount( Course course, Piece[] parts, IReadOnlySet<int> ignoredIds )
	{
		var ids = IdsOf( parts );
		string problem = null;
		for ( int i = 0; i < parts.Length; i++ )
		{
			if ( parts[i].Info.IsStructure || IsMountedWithin( ids, parts[i] ) ) continue;
			int? support = Placing.FindSupport( course, parts[i], ignoredIds );
			if ( support == null ) problem = "Nothing to fix it to";
			parts[i] = parts[i] with { Mount = support ?? 0 };
		}
		return new( parts, problem );
	}
}
