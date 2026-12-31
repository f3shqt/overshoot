namespace Overshoot;

public readonly record struct DragCount( int X, int Y );

public readonly record struct DragOutcome( Change Change, string Problem, bool[] CanStand );

public static class DragFill
{
	const int MaxParts = 128;

	public static DragCount Count( Piece first, Vector3 drag )
	{
		var info = first.Info;
		if ( info.IsProp || info.Kind == PieceKind.BankedTurn ) return default;
		var local = first.Rotation.Inverse * drag;
		int x = StructureSnapping.IsBank( info ) ? 0 : WholeParts( local.x, info.Size.x );
		int y = WholeParts( local.y, info.Size.y );
		if ( Math.Abs( x ) >= Math.Abs( y ) )
		{
			var (longer, shorter) = LimitArea( x, y );
			return new( longer, shorter );
		}
		else
		{
			var (longer, shorter) = LimitArea( y, x );
			return new( shorter, longer );
		}
	}

	static int WholeParts( float distance, float size ) => (int)MathF.Round( Math.Clamp( distance / size, -MaxParts, MaxParts ) );

	static (int Longer, int Shorter) LimitArea( int longer, int shorter )
	{
		longer = Math.Clamp( longer, 1 - MaxParts, MaxParts - 1 );
		int maxShorter = MaxParts / (Math.Abs( longer ) + 1) - 1;
		return (longer, Math.Clamp( shorter, -maxShorter, maxShorter ));
	}

	public static List<Spot> Spots( Course course, Spot first, DragCount count )
	{
		if ( count == default ) return new() { first };
		return first.Piece.Info.IsPad ? PadSpots( course, first, count ) : StructureSpots( course, first.Piece, count );
	}

	static List<Spot> PadSpots( Course course, Spot first, DragCount count )
	{
		var size = first.Piece.Info.Size;
		var alongRow = new Vector3( Math.Sign( count.X ) * size.x, 0, 0 );
		var toNextRow = new Vector3( 0, Math.Sign( count.Y ) * size.y, 0 );
		var spots = new List<Spot>();
		var rowStart = first;
		for ( int row = 0; row <= Math.Abs( count.Y ); row++ )
		{
			if ( row > 0 ) rowStart = PadSnapping.NextAlongSurface( course, rowStart.Piece, toNextRow );
			spots.Add( rowStart );
			for ( int i = 1; i <= Math.Abs( count.X ); i++ ) spots.Add( PadSnapping.NextAlongSurface( course, spots[^1].Piece, alongRow ) );
		}
		return spots;
	}

	static List<Spot> StructureSpots( Course course, Piece first, DragCount count )
	{
		var info = first.Info;
		int quarter = Math.Max( 0, Placing.QuarterOf( first.Rotation ) );
		int directionX = Math.Sign( count.X ), directionY = Math.Sign( count.Y );
		Piece Offset( Vector3 local ) => first with { Position = first.Position + Placing.TurnByQuarters( local, quarter ) };

		float rise = info.Rise > 0 ? directionX * info.Rise : 0;
		// Dragging a ramp back builds the way up to it. With no room below, the run starts at the foot instead.
		bool startsAtFoot = rise < 0 && StructureSnapping.IsSunk( course, Offset( new( -info.Size.x, 0, -info.Rise ) ) );
		float lift = startsAtFoot ? info.Rise * Math.Abs( count.X ) : 0;

		var spots = new List<Spot>();
		for ( int row = 0; row <= Math.Abs( count.Y ); row++ )
			for ( int i = 0; i <= Math.Abs( count.X ); i++ )
				spots.Add( new( Offset( new( i * directionX * info.Size.x, row * directionY * info.Size.y, i * rise + lift ) ) ) );
		return spots;
	}

	public static DragOutcome Settle( Course course, IReadOnlyList<Spot> spots, IReadOnlyList<BBox> bodies )
	{
		var problem = spots.Select( spot => spot.Problem ).FirstOrDefault( each => each != null );
		if ( problem == null )
		{
			var whole = Placing.Request( spots.Select( spot => spot.Piece ) );
			problem = course.FindProblem( whole, bodies );
			if ( problem == null ) return new( whole, null, spots.Select( _ => true ).ToArray() );
		}
		var canStand = spots.Select( spot => spot.Problem == null && course.FindProblem( spot.Change, bodies ) == null ).ToArray();
		var standing = spots.Where( ( _, i ) => canStand[i] ).Select( spot => spot.Piece ).ToArray();
		if ( standing.Length == 0 ) return new( null, problem, canStand );
		var part = Placing.Request( standing );
		var clash = course.FindProblem( part, bodies );
		return clash == null ? new( part, null, canStand ) : new( null, clash, new bool[spots.Count] );
	}
}
