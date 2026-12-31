namespace Overshoot;

/// <summary>Front is +X and Left is +Y in the part's own space. Start and End are the two ends of a bank's ride.</summary>
public enum Edge { Front, Back, Left, Right, Top, Start, End }

/// <summary>A place on a part that the player pulls to change one setting, in the part's own space.</summary>
public readonly record struct Grip( PieceSetting Setting, Edge Edge, Vector3 At, Vector3 Pull )
{
	public bool IsSameAs( Grip other ) => Setting == other.Setting && Edge == other.Edge;
}

public static class Grips
{
	static readonly (Edge Edge, Vector3 Way)[] lengthwise = { (Edge.Front, Vector3.Forward), (Edge.Back, Vector3.Backward) };
	static readonly (Edge Edge, Vector3 Way)[] crosswise = { (Edge.Left, Vector3.Left), (Edge.Right, Vector3.Right) };

	public static IEnumerable<Grip> Of( Piece part ) => part.Info.Track is { } track ? OnBank( track ) : part.Info.Options.SelectMany( option => OnBox( part, option.Setting ) );

	public static Grip Matching( Piece part, Grip grip ) => Of( part ).First( grip.IsSameAs );

	static IEnumerable<Grip> OnBox( Piece part, PieceSetting setting ) => setting switch
	{
		PieceSetting.Length => lengthwise.Select( side => OnSide( part, setting, side.Edge, side.Way ) ),
		PieceSetting.Width => crosswise.Select( side => OnSide( part, setting, side.Edge, side.Way ) ),
		PieceSetting.Size => lengthwise.Concat( crosswise ).Select( side => OnSide( part, setting, side.Edge, side.Way ) ),
		PieceSetting.Height => new[] { new Grip( setting, Edge.Top, Peak( part ), Vector3.Up ) },
		_ => Array.Empty<Grip>()
	};

	static Grip OnSide( Piece part, PieceSetting setting, Edge edge, Vector3 way )
	{
		if ( part.Info.Flag ) return new( setting, edge, way * part.Value( PieceSetting.Size ), way );
		var foot = way * part.Info.Size / 2;
		return new( setting, edge, foot.WithZ( part.Info.TopAt( foot.x, foot.y ) / 2 ), way );
	}

	static Vector3 Peak( Piece part )
	{
		var info = part.Info;
		if ( info.Flag ) return Vector3.Up * part.Value( PieceSetting.Height );
		if ( info.Kind == PieceKind.CornerRamp ) return new( info.Size.x / 2, info.Size.y / 2, info.Size.z );
		return new( info.Rise > 0 ? info.Size.x / 2 : 0, 0, info.Size.z );
	}

	static IEnumerable<Grip> OnBank( Track track )
	{
		var start = track.Section( 0 );
		var end = track.Section( track.Slices );
		var middle = track.Section( track.Slices / 2 ).Zip( track.Section( (track.Slices + 1) / 2 ), ( a, b ) => (a + b) / 2 ).ToArray();
		yield return new( PieceSetting.Width, Edge.Start, Centre( start ), -Ahead( start ) );
		yield return new( PieceSetting.Width, Edge.End, Centre( end ), Ahead( end ) );
		yield return new( PieceSetting.Length, Edge.Front, BackFoot( middle ), Across( middle ) );
		if ( track.TwoSided ) yield return new( PieceSetting.Length, Edge.Back, FrontFoot( middle ), -Across( middle ) );
		yield return new( PieceSetting.Height, Edge.Top, Crest( middle ), Vector3.Up );
		yield return new( PieceSetting.StartRise, Edge.Start, Crest( start ), Vector3.Up );
		yield return new( PieceSetting.EndRise, Edge.End, Crest( end ), Vector3.Up );
		yield return new( PieceSetting.Turn, Edge.End, Centre( end ), -Across( end ) );
	}

	static Vector3 FrontFoot( Vector3[] section ) => section[0];
	static Vector3 BackFoot( Vector3[] section ) => section[1];
	static Vector3 Crest( Vector3[] section ) => section[2];
	static Vector3 Centre( Vector3[] section ) => (section[0] + section[1] + section[2]) / 3;
	static Vector3 Across( Vector3[] section ) => (BackFoot( section ) - FrontFoot( section )).Normal;
	static Vector3 Ahead( Vector3[] section ) => Placing.Turn( Across( section ), 1 );
}
