namespace Overshoot;

/// <summary>The part in hand. Facing is the quarter the player looked along when they took it. Quarters and
/// Fine count presses of R from whatever direction the surface suggests, so a ramp aimed at a ramp continues it
/// and two presses make it come back down.</summary>
public readonly record struct Hand( PieceKind Kind, int Facing = 0, int Quarters = 0, int Fine = 0, PieceSettings Settings = default )
{
	public PieceInfo Info => PieceInfo.Of( Kind, Settings );
	public Piece NewPiece( Vector3 position, Rotation rotation, int mount = 0 ) => new( -1, Kind, position, rotation, mount, Settings: Settings );
}

/// <summary>Where one part would go. Problem is null, or a few words for the player.</summary>
public readonly record struct Spot( Piece Piece, string Problem = null )
{
	public Change Change => Placing.Make( new[] { Piece } );
}

/// <summary>All the snapping rules. Records in, records out.</summary>
public static class Placing
{
	public const float Grid = 50, Layer = 25, ZoneGrid = 100, Degrees = 15;
	/// <summary>The least upward part of a normal that props still stand on.</summary>
	public const float LevelEnough = .9f;
	/// <summary>Most parts in one drag or selection.</summary>
	public const int Limit = 4096;

	// ---- quarter turns, exact so that rebuilt parts land on the same numbers ----

	static readonly Rotation[] quarters =
	{
		Rotation.Identity, new( 0, 0, .70710678f, .70710678f ), new( 0, 0, 1, 0 ), new( 0, 0, .70710678f, -.70710678f )
	};

	public static int Wrap( int q ) => (q % 4 + 4) % 4;
	public static Rotation Quarter( int q ) => quarters[Wrap( q )];
	public static Vector3 Turn( Vector3 v, int q ) => Wrap( q ) switch
	{
		1 => new( -v.y, v.x, v.z ), 2 => new( -v.x, -v.y, v.z ), 3 => new( v.y, -v.x, v.z ), _ => v
	};
	static Vector3 Way( int q ) => Turn( Vector3.Forward, q );

	public static bool IsUpright( Rotation r ) => r.Up.z >= .9999f;

	/// <summary>Exactly a quarter turn when it is as good as one.</summary>
	public static Rotation Tidied( Rotation r ) => QuarterOf( r ) is >= 0 and var quarter ? Quarter( quarter ) : r.Normal;

	/// <summary>Whole grid squares sideways and whole layers up.</summary>
	public static Vector3 InSteps( Vector3 shift )
	{
		static float Whole( float length, float step ) => MathF.Round( length / step ) * step;
		return new( Whole( shift.x, Grid ), Whole( shift.y, Grid ), Whole( shift.z, Layer ) );
	}

	/// <summary>0 to 3 for an upright quarter turn, otherwise -1.</summary>
	public static int QuarterOf( Rotation r )
	{
		if ( !IsUpright( r ) ) return -1;
		var f = r.Forward;
		for ( int q = 0; q < 4; q++ )
			if ( Vector3.Dot( f, Way( q ) ) > .9999f ) return q;
		return -1;
	}

	public static float YawOf( Vector3 way ) => MathF.Atan2( way.y, way.x ) * 180 / MathF.PI;
	public static int Nearest( Vector3 look ) => Wrap( (int)MathF.Round( YawOf( look ) / 90 ) );

	/// <summary>Centre of a span so that its ends land on grid lines, for any size. Thin parts also fit between two lines.</summary>
	public static float Snap( float v, float size, float line = 0 )
	{
		float step = MathF.Min( Grid, size );
		return MathF.Round( (v - size / 2 - line) / step ) * step + line + size / 2;
	}

	static Vector2 Footprint( PieceInfo info, int q ) => Wrap( q ) % 2 == 0 ? new( info.Size.x, info.Size.y ) : new( info.Size.y, info.Size.x );

	/// <summary>Give new parts their request numbers.</summary>
	public static Change Make( IEnumerable<Piece> pieces ) => new() { Added = pieces.Select( ( p, i ) => p with { Id = -1 - i } ).ToArray() };

	public static Spot At( Course course, Aim aim, Hand hand, IReadOnlySet<int> skip = null )
	{
		var info = hand.Info;
		return info.Track != null ? InRun( course, aim, hand, skip ) : info.Structure ? Structure( course, aim, hand, skip ) : info.Zone ? Zone( aim, hand ) : info.Pad ? Pad( course, aim, hand, skip ) : Prop( aim, hand );
	}

	/// <summary>What a part in hand can rest on. Structures look straight through plates and props.</summary>
	public static Func<Piece, bool> Targets( PieceKind kind, IReadOnlySet<int> skip = null ) => p =>
		(p.Info.Structure || Pads.IsStrip( kind ) && Pads.IsStrip( p.Kind )) && skip?.Contains( p.Id ) != true;

	// ---- zones ----

	/// <summary>On the ground, on a part, or on the overhead working plane.</summary>
	static Spot Zone( Aim aim, Hand hand )
	{
		int turn = Wrap( hand.Facing + hand.Quarters );
		var size = Footprint( hand.Info, turn );
		return new( hand.NewPiece( new( Snap( aim.Point.x, size.x ), Snap( aim.Point.y, size.y ), aim.Point.z ), Quarter( turn ) ) );
	}

	/// <summary>A zone drawn from corner to corner, counted in squares of the zone grid.</summary>
	static Piece Drawn( Piece first, int x, int y )
	{
		int Steps( PieceSetting side, int squares ) => first.Info.Option( side ).Nearest( MathF.Max( 1, Math.Abs( squares ) ) * ZoneGrid );
		var middle = first.Position + first.Rotation * (new Vector3( x, y, 0 ) * ZoneGrid / 2);
		return first with { Position = middle, Settings = first.Settings.With( PieceSetting.Length, Steps( PieceSetting.Length, x ) ).With( PieceSetting.Width, Steps( PieceSetting.Width, y ) ) };
	}

	// ---- surf banks ----

	/// <summary>Aimed at another bank it carries on the run. Anywhere else it starts like a straight one would, and bends from there.</summary>
	static Spot InRun( Course course, Aim aim, Hand hand, IReadOnlySet<int> skip )
	{
		if ( hand.Quarters == 0 && course.Find( aim.Piece ) is Piece host && Runs.CanJoin( host ) )
			return new( Runs.Extended( course, host, hand.NewPiece( default, Rotation.Identity ), aim.Point, skip ) );
		var straight = Structure( course, aim, hand with { Settings = hand.Settings.Straight }, skip ).Piece;
		return new( Runs.Bent( straight, hand.Settings, hand.Fine * Degrees ) );
	}

	// ---- structures ----

	/// <summary>An edge that parts join at. At is on the riding surface. Side is the quarter it faces.</summary>
	readonly record struct Port( Vector3 At, float Width );

	static bool Sloped( PieceInfo info ) => info.Rise > 0;
	/// <summary>Too steep to walk up. These go side by side sooner than end to end.</summary>
	static bool Bank( PieceInfo info ) => info.Rise >= info.Size.x * .75f;
	static bool Corner( PieceInfo info ) => info.Kind == PieceKind.CornerRamp;
	static bool Walkable( PieceInfo info ) => Sloped( info ) && !Bank( info );

	static Port PortOf( PieceInfo info, int side, bool lowEdge = false )
	{
		float a = info.Size.x / 2, b = info.Size.y / 2;
		if ( Corner( info ) && lowEdge ) return side == 0 ? new( new( a, -b, 0 ), info.Size.y ) : new( new( -a, b, 0 ), info.Size.x );
		if ( Sloped( info ) )
		{
			if ( side == 0 ) return new( new( a, 0, info.Rise ), info.Size.y );
			if ( side == 2 ) return new( new( -a, 0, 0 ), info.Size.y );
			// Side by side ramps line up at the foot, whatever their lengths.
			return new( new( lowEdge ? -a : 0, side == 1 ? b : -b, 0 ), info.Size.x );
		}
		var at = Turn( Vector3.Forward, side );
		return new( new( at.x * a, at.y * b, info.Size.z ), side % 2 == 0 ? info.Size.y : info.Size.x );
	}

	/// <summary>Sideways offset that keeps the edges on the grid and follows the crosshair along a wider edge.</summary>
	static float Slide( float wide, float mine, float aimed )
	{
		float room = MathF.Abs( wide - mine ) / 2, odd = room % Grid;
		if ( mine >= wide ) return odd < 1 ? 0 : MathF.Sign( aimed + .001f ) * odd;
		return Math.Clamp( MathF.Round( (aimed - odd) / Grid ) * Grid + odd, -room, room );
	}

	static Piece Join( Piece host, int hostQuarter, int side, Hand mine, int turn, Vector3 aimed, bool lowEdge = false )
	{
		int facing = Wrap( hostQuarter + side );
		var theirs = PortOf( host.Info, side, lowEdge );
		var ours = PortOf( mine.Info, Wrap( facing + 2 - turn ), lowEdge );
		var edge = host.Position + Turn( theirs.At, hostQuarter );
		var along = Way( facing + 1 );
		float slide = lowEdge ? 0 : Slide( theirs.Width, ours.Width, Vector3.Dot( aimed - edge, along ) );
		return mine.NewPiece( edge + along * slide - Turn( ours.At, turn ), Quarter( turn ) );
	}

	/// <summary>Against a side at the aimed layer, counted from the foot of the part aimed at.</summary>
	static Piece Beside( Piece host, int hostQuarter, int side, Hand mine, int turn, Vector3 aimed )
	{
		var p = Join( host, hostQuarter, side, mine, turn, aimed );
		float step = MathF.Min( Grid, MathF.Max( Layer, mine.Info.Size.z ) );
		float up = MathF.Max( 0, MathF.Floor( (aimed.z - host.Position.z + .01f) / step ) * step );
		return p with { Position = p.Position.WithZ( host.Position.z + up ) };
	}

	static bool Sunk( Course course, Piece p ) => course.Check( Make( new[] { p } ) ) is "Under the ground" or "Too low";

	static Spot Structure( Course course, Aim aim, Hand hand, IReadOnlySet<int> skip )
	{
		var mine = hand.Info;
		int turn = Wrap( hand.Facing + hand.Quarters );
		if ( aim.Piece == 0 || course.Find( aim.Piece ) is not Piece host )
		{
			var size = Footprint( mine, turn );
			var at = new Vector3( Snap( aim.Point.x, size.x ), Snap( aim.Point.y, size.y ), 0 );
			return new( hand.NewPiece( at.WithZ( aim.Air ? aim.Point.z : Level( course.Ground, mine, at, turn ) ), Quarter( turn ) ) );
		}
		int hq = QuarterOf( host.Rotation );
		var theirs = host.Info;
		if ( hq < 0 || !theirs.Structure || theirs.Freeform ) return new( Loose( aim, hand, turn, default ) );
		var local = Turn( aim.Point - host.Position, -hq );
		var normal = Turn( aim.Normal, -hq );
		if ( normal.z < -.5f ) return new( Loose( aim, hand, turn, host ) );

		Piece To( int side, int yaw, bool pair = false ) => Join( host, hq, side, hand, Wrap( yaw ), aim.Point, pair );
		Piece First( Piece a, Piece b ) => Sunk( course, a ) ? b : a;
		bool box = !Sloped( mine );
		int sideways = local.y >= 0 ? 1 : 3;

		if ( hand.Quarters == 0 && Corner( mine ) && Walkable( theirs ) && MathF.Abs( local.y ) > theirs.Size.y / 4 )
			return new( To( sideways, sideways == 3 ? hq : hq - 1, true ) );
		if ( Corner( theirs ) && normal.z > -.1f && (normal.z > .5f || normal.x + normal.y > .9f) )
		{
			int high = normal.z > .5f ? local.y > local.x ? 1 : 0 : normal.y > .9f ? 1 : 0;
			if ( hand.Quarters == 0 && Walkable( mine ) ) return new( To( high, high == 1 ? hq : hq + 1, true ) );
			if ( normal.z > .5f ) return new( To( high, turn ) );
		}

		if ( Sloped( theirs ) )
		{
			bool back = normal.x > .9f, flank = MathF.Abs( normal.y ) > .9f, high = back || local.x > 0;
			if ( flank ) sideways = normal.y > 0 ? 1 : 3;
			if ( Sloped( mine ) && Bank( mine ) == Bank( theirs ) )
			{
				int yaw = Wrap( hq + hand.Quarters );
				if ( Bank( mine ) )
				{
					if ( hand.Quarters == 0 ) return new( Onward( course, To( sideways, yaw, true ), sideways, skip, true ) );
					if ( hand.Quarters % 2 == 0 && !flank ) return new( To( high ? 0 : 2, yaw ) );
					return new( To( sideways, yaw ) );
				}
				if ( flank ) return new( hand.Quarters == 0 ? Onward( course, To( sideways, yaw, true ), sideways, skip, true ) : To( sideways, yaw ) );
				if ( back && local.z < theirs.Rise / 2 ) return new( Beside( host, hq, 0, hand, yaw, aim.Point ) );
				Piece Run( int side ) => hand.Quarters == 0 ? Onward( course, To( side, yaw ), side, skip ) : To( side, yaw );
				return new( high ? First( Run( 0 ), Run( 0 ) ) : First( Run( 2 ), Run( 0 ) ) );
			}
			if ( flank ) return new( Beside( host, hq, sideways, hand, turn, aim.Point ) );
			if ( back && local.z < theirs.Rise / 2 ) return new( Beside( host, hq, 0, hand, turn, aim.Point ) );
			var top = To( 0, box ? turn : hq + hand.Quarters );
			if ( high ) return new( top );
			var foot = To( 2, box ? turn : hq + hand.Quarters );
			return new( First( foot, top ) );
		}

		if ( normal.z > .5f ) return new( Loose( aim, hand, turn, host ) );
		int face = Nearest( normal );
		int outward = Wrap( hq + face );
		if ( box ) return new( Beside( host, hq, face, hand, turn, aim.Point ) );
		// A ramp faces the wall and meets its top, or climbs on from the top.
		if ( local.z > theirs.Size.z / 2 && (turn - outward) % 2 == 0 )
		{
			var flush = To( face, turn );
			if ( flush.Position.z >= course.Ground.HeightAt( flush.Position ) - 2 ) return new( flush );
		}
		return new( Beside( host, hq, face, hand, turn, aim.Point ) );
	}

	/// <summary>Aiming anywhere along a finished run adds to its end.</summary>
	static Piece Onward( Course course, Piece next, int side, IReadOnlySet<int> skip, bool lowEdge = false )
	{
		for ( int i = 0; i < 32; i++ )
		{
			int q = QuarterOf( next.Rotation );
			Piece? taken = null;
			foreach ( var p in course.Near( next.Position, 1 ) )
				if ( p.Kind == next.Kind && (p.Position - next.Position).Length < .1f && QuarterOf( p.Rotation ) == q && skip?.Contains( p.Id ) != true ) taken = p;
			if ( taken is not Piece host ) return next;
			next = Join( host, q, side, new( next.Kind, Settings: next.Settings ), q, host.Position + Turn( PortOf( host.Info, side, lowEdge ).At, q ), lowEdge );
		}
		return next;
	}

	/// <summary>On top, underneath, or against a part that is not square to the grid.</summary>
	static Piece Loose( Aim aim, Hand mine, int turn, Piece host )
	{
		var size = Footprint( mine.Info, turn );
		var line = Vector3.Zero;
		if ( host.Id != 0 )
		{
			var corner = Solids.Bounds( host ).Mins;
			line = new( corner.x - MathF.Floor( corner.x / Grid + .001f ) * Grid, corner.y - MathF.Floor( corner.y / Grid + .001f ) * Grid, 0 );
		}
		var p = aim.Point;
		var n = aim.Normal;
		if ( MathF.Abs( n.z ) < .5f )
		{
			p += Way( Nearest( n ) ) * (MathF.Abs( n.x ) > MathF.Abs( n.y ) ? size.x : size.y) / 2;
			p.z = MathF.Floor( p.z / Layer ) * Layer;
		}
		else if ( n.z < 0 ) p.z -= mine.Info.Size.z;
		return mine.NewPiece( new Vector3( Snap( p.x, size.x, line.x ), Snap( p.y, size.y, line.y ), p.z ), Quarter( turn ) );
	}

	/// <summary>Base height on the ground. Level ground is used exactly. On rough ground this is the lowest layer
	/// that keeps the riding surface out of the dirt.</summary>
	public static float Level( Ground ground, PieceInfo info, Vector3 at, int turn )
	{
		float low = float.MaxValue, high = float.MinValue, need = float.MinValue;
		static int Steps( float size ) => (int)MathF.Ceiling( size / 50 );
		int nx = Steps( info.Size.x ), ny = Steps( info.Size.y );
		for ( int i = 0; i <= nx; i++ )
			for ( int j = 0; j <= ny; j++ )
			{
				// Just inside the edge, so a neighbouring cliff does not count.
				var p = new Vector3( (i / (float)nx - .5f) * (info.Size.x - 1), (j / (float)ny - .5f) * (info.Size.y - 1), 0 );
				var w = at + Turn( p, turn );
				if ( !ground.Solid( w ) ) continue;
				float g = ground.HeightAt( w ), top;
				if ( Sloped( info ) || Corner( info ) || info.Track != null ) top = info.TopAt( p.x, p.y );
				else top = MathF.Max( 0, info.Size.z - Layer );
				low = MathF.Min( low, g );
				high = MathF.Max( high, g );
				need = MathF.Max( need, g - top );
			}
		if ( low > high ) return MathF.Round( ground.HeightAt( at ) / Layer ) * Layer;
		if ( high - low < 1 )
		{
			float layer = MathF.Round( high / Layer ) * Layer;
			return MathF.Abs( layer - high ) < .5f ? layer : high;
		}
		return MathF.Ceiling( (MathF.Max( need, low ) - 2) / Layer ) * Layer;
	}

	// ---- plates ----

	static Rotation Tangent( Vector3 forward, Vector3 up, int fine )
	{
		var r = Rotation.LookAt( forward, up );
		if ( fine != 0 ) r = Rotation.FromAxis( up, fine * Degrees ) * r;
		return r.Normal;
	}

	static Vector3 OnPlane( Vector3 v, Vector3 normal ) => (v - normal * Vector3.Dot( v, normal )).Normal;

	/// <summary>The direction a plate takes before the player turns it.</summary>
	public static Vector3 Lead( Vector3 normal, int facing )
	{
		var way = Way( facing );
		if ( MathF.Abs( normal.z ) > .985f || normal.z < -.3f ) return OnPlane( way, normal );
		var up = OnPlane( Vector3.Up, normal );
		if ( normal.z < .3f ) return up;
		float climb = Vector3.Dot( way, up );
		// Along a surf bank is as useful as up it. On a ramp the slope always wins.
		if ( normal.z < .7f )
		{
			var along = Vector3.Cross( normal, up ).Normal;
			float side = Vector3.Dot( way, along );
			if ( MathF.Abs( side ) > MathF.Abs( climb ) ) return along * MathF.Sign( side );
		}
		return climb < -.1f ? -up : up;
	}

	static Spot Pad( Course course, Aim aim, Hand hand, IReadOnlySet<int> skip )
	{
		var info = hand.Info;
		if ( Pads.IsStrip( hand.Kind ) && Chain( course, aim, hand, skip ) is Spot linked ) return linked;
		if ( hand.Kind == PieceKind.Rebound ) aim = PreferWall( course, aim, skip );
		var up = aim.Normal;
		var lead = Lead( up, hand.Facing );
		var pose = Tangent( lead, up, hand.Fine );
		if ( aim.Piece == 0 || course.Find( aim.Piece ) is not Piece host )
		{
			var p = new Vector3( MathF.Round( aim.Point.x / Layer ) * Layer, MathF.Round( aim.Point.y / Layer ) * Layer, 0 );
			if ( !course.Ground.Solid( p ) ) p = aim.Point;
			p.z = course.Ground.Sample( p.x, p.y, out up );
			return new( hand.NewPiece( p, Tangent( Lead( up, hand.Facing ), up, hand.Fine ) ) );
		}
		if ( aim.Face == null ) return new( hand.NewPiece( aim.Point, pose, host.Id ) );

		// Snap from the middle of the face, and keep the plate on it when it fits.
		var u = MathF.Abs( up.z ) > .985f ? host.Rotation.Forward : OnPlane( Vector3.Up, up );
		var v = Vector3.Cross( up, u ).Normal;
		var back = host.Rotation.Inverse;
		var spans = new[] { aim.Face.Span( back * u ), aim.Face.Span( back * v ) };
		var offset = aim.Point - host.Position;
		var at = host.Position + up * aim.Face.Offset;
		for ( int i = 0; i < 2; i++ )
		{
			var axis = i == 0 ? u : v;
			var (low, high) = spans[i];
			float middle = (low + high) / 2, half = MathF.Abs( Vector3.Dot( pose.Forward, axis ) ) * info.Size.x / 2 + MathF.Abs( Vector3.Dot( pose.Left, axis ) ) * info.Size.y / 2;
			float d = MathF.Round( (Vector3.Dot( offset, axis ) - middle) / Layer ) * Layer, room = (high - low) / 2 - half;
			if ( room >= -.1f ) d = Math.Clamp( d, -MathF.Max( room, 0 ), MathF.Max( room, 0 ) );
			at += axis * (middle + d);
		}
		return new( hand.NewPiece( at, pose, host.Id ) );
	}

	static readonly Vector3[] sides = { Vector3.Forward, Vector3.Backward, Vector3.Left, Vector3.Right };

	/// <summary>From the middle of one plate to the middle of a neighbour that touches it on this side.</summary>
	static Vector3 StepTo( PieceInfo from, PieceInfo next, Vector3 side ) => side * (from.Size + next.Size) / 2;

	/// <summary>End to end or side by side with a strip that is aimed at, or almost.</summary>
	static Spot? Chain( Course course, Aim aim, Hand hand, IReadOnlySet<int> skip )
	{
		var mine = hand.Info;
		Vector3 side = default;
		Piece last = default;
		if ( aim.Piece != 0 && course.Find( aim.Piece ) is Piece aimed && Pads.IsStrip( aimed.Kind ) )
		{
			var p = aimed.Rotation.Inverse * (aim.Point - aimed.Position) / aimed.Info.Size;
			side = MathF.Abs( p.x ) >= MathF.Abs( p.y ) ? new( p.x < 0 ? -1 : 1, 0, 0 ) : new( 0, p.y < 0 ? -1 : 1, 0 );
			last = aimed;
		}
		else
		{
			var way = Tangent( Lead( aim.Normal, hand.Facing ), aim.Normal, hand.Fine ).Forward;
			float best = 34;
			foreach ( var strip in course.Near( aim.Point, 80 + mine.Size.Length / 2 ) )
			{
				if ( !Pads.IsStrip( strip.Kind ) || skip?.Contains( strip.Id ) == true || MathF.Abs( Vector3.Dot( strip.Rotation.Forward, way ) ) < .64f ) continue;
				var p = strip.Rotation.Inverse * (aim.Point - strip.Position);
				foreach ( var s in sides )
				{
					float d = (p - StepTo( strip.Info, mine, s )).Length;
					if ( d >= best ) continue;
					best = d;
					side = s;
					last = strip;
				}
			}
		}
		if ( last.Id == 0 ) return null;
		for ( int i = 0; i < 64; i++ )
		{
			var next = Follow( course, last, last with { Kind = hand.Kind, Settings = hand.Settings }, StepTo( last.Info, mine, side ), skip );
			Piece? taken = null;
			foreach ( var p in course.Near( next.Piece.Position, 2 ) )
				if ( Pads.IsStrip( p.Kind ) && skip?.Contains( p.Id ) != true && (p.Position - next.Piece.Position).Length < 12 ) taken = p;
			if ( taken is not Piece strip ) return next;
			last = strip;
		}
		return null;
	}

	public static Spot Follow( Course course, Piece last, Vector3 step ) => Follow( course, last, last, step );

	/// <summary>The next plate one step along the surface. Flat runs keep the exact pitch. At a fold the plate
	/// takes the new slope and moves on just far enough to clear the last one.</summary>
	static Spot Follow( Course course, Piece last, Piece another, Vector3 step, IReadOnlySet<int> skip = null )
	{
		bool Solid( Piece p ) => p.Info.Structure && skip?.Contains( p.Id ) != true;
		const float Above = 60;
		var up = last.Rotation.Up;
		var way = last.Rotation * step;
		var at = last.Position + way;
		var next = another with { Id = -1, Position = at, Mount = 0 };
		if ( Aiming.Inside( course, at + up * Above, Solid ) ) return new( next, "Too steep to join" );
		var hit = Aiming.Cast( course, at + up * Above, -up, Above * 2, Solid );
		if ( !hit.Hit ) return new( next, "Nothing to fix it to" );
		if ( MathF.Abs( hit.Distance - Above ) < 1 && Vector3.Dot( hit.Normal, up ) > .998f ) return new( next with { Mount = hit.Piece } );
		var forward = OnPlane( last.Rotation.Forward, hit.Normal );
		var on = OnPlane( way, hit.Normal );
		next = next with { Position = hit.Point, Rotation = Tangent( forward, hit.Normal, 0 ), Mount = hit.Piece };
		for ( int i = 0; i < 12 && Solids.Overlap( next, last, 1.4f ); i++ ) next = next with { Position = next.Position + on * 5 };
		return new( next );
	}

	static Aim PreferWall( Course course, Aim aim, IReadOnlySet<int> skip )
	{
		if ( aim.Normal.z < .5f ) return aim;
		float best = 80;
		var found = aim;
		foreach ( var p in course.Near( aim.Point, best ) )
		{
			if ( !p.Info.Structure || skip?.Contains( p.Id ) == true ) continue;
			foreach ( var f in Aiming.Shape( p.Info )[0] )
			{
				var n = p.Rotation * f.Normal;
				if ( MathF.Abs( n.z ) > .3f || Vector3.Dot( aim.Eye - aim.Point, n ) <= 0 ) continue;
				var offset = aim.Point - p.Position;
				float gap = Vector3.Dot( offset, n ) - f.Offset;
				if ( gap < -40 ) continue;
				var u = OnPlane( Vector3.Up, n );
				var v = Vector3.Cross( n, u ).Normal;
				var back = p.Rotation.Inverse;
				var tall = f.Span( back * u );
				var wide = f.Span( back * v );
				if ( tall.High - tall.Low < 50 ) continue;
				var on = p.Position + n * f.Offset + u * Math.Clamp( Vector3.Dot( offset, u ), tall.Low, tall.High ) + v * Math.Clamp( Vector3.Dot( offset, v ), wide.Low, wide.High );
				float d = (on - aim.Point).Length;
				if ( d >= best ) continue;
				best = d;
				found = aim with { Point = on, Normal = n, Piece = p.Id, Face = f };
			}
		}
		return found;
	}

	// ---- boombox ----

	static Spot Prop( Aim aim, Hand hand )
	{
		// The front of a speaker looks back at whoever puts it down.
		float yaw = hand.Facing * 90 + (hand.Kind == PieceKind.Boombox ? 180 : 0) + hand.Fine * Degrees;
		var p = hand.NewPiece( aim.Point, Rotation.FromYaw( yaw ).Normal, aim.Piece );
		return new( p, aim.Normal.z < LevelEnough ? "Needs a level spot" : null );
	}

	/// <summary>What a plate or prop at this exact pose would be fixed to. Null when it would hang in the air.</summary>
	public static int? Support( Course course, Piece piece, Func<Piece, bool> filter = null )
	{
		var up = piece.Rotation.Up;
		var hit = Aiming.Cast( course, piece.Position + up * 8, -up, 16, p => p.Info.Structure && (filter == null || filter( p )) );
		if ( !hit.Hit || MathF.Abs( hit.Distance - 8 ) > 2 || Vector3.Dot( hit.Normal, up ) < (piece.Info.Pad ? .97f : LevelEnough) ) return null;
		return hit.Piece;
	}

	// ---- lines and areas ----

	/// <summary>Whole parts covered by a drag, in the first part's own axes. Signs give the direction.</summary>
	public static (int X, int Y) Counts( Piece first, Vector3 drag )
	{
		var info = first.Info;
		if ( info.Prop ) return (0, 0);
		var d = first.Rotation.Inverse * drag;
		if ( info.Zone ) return ((int)MathF.Round( d.x / ZoneGrid ), (int)MathF.Round( d.y / ZoneGrid ));
		if ( info.Track != null ) return (0, Runs.LengthsAlong( info.Track, d ));
		int x = Bank( info ) ? 0 : (int)MathF.Round( Math.Clamp( d.x / info.Size.x, -Limit, Limit ) );
		int y = (int)MathF.Round( Math.Clamp( d.y / info.Size.y, -Limit, Limit ) );
		var (columns, rows) = Trimmed( Math.Abs( x ) + 1, Math.Abs( y ) + 1 );
		return (Math.Sign( x ) * (columns - 1), Math.Sign( y ) * (rows - 1));
	}

	/// <summary>An area that is too large shrinks on both sides, so it keeps the shape that was dragged.</summary>
	static (int Columns, int Rows) Trimmed( int columns, int rows )
	{
		if ( columns * (long)rows <= Limit ) return (columns, rows);
		float shrink = MathF.Sqrt( Limit / ((float)columns * rows) );
		columns = Math.Max( 1, (int)(columns * shrink) );
		rows = Math.Max( 1, (int)(rows * shrink) );
		return (Math.Min( columns, Limit / rows ), Math.Min( rows, Limit / columns ));
	}

	/// <summary>Every part of a drag, the first one first.</summary>
	public static List<Spot> Fill( Course course, Spot first, int x, int y )
	{
		var info = first.Piece.Info;
		var result = new List<Spot> { first };
		if ( x == 0 && y == 0 ) return result;
		if ( info.Zone ) return new() { new( Drawn( first.Piece, x, y ) ) };
		if ( info.Track != null )
		{
			for ( int i = 0; i < Math.Abs( y ); i++ ) result.Add( new( Runs.Joined( result[^1].Piece, first.Piece, atEnd: y > 0 ) ) );
			return result;
		}
		int sx = Math.Sign( x ), sy = Math.Sign( y );
		if ( info.Pad )
		{
			for ( int j = 0; j <= Math.Abs( y ); j++ )
			{
				if ( j > 0 ) result.Add( Follow( course, result[(j - 1) * (Math.Abs( x ) + 1)].Piece, new( 0, sy * info.Size.y, 0 ) ) );
				for ( int i = 1; i <= Math.Abs( x ); i++ ) result.Add( Follow( course, result[^1].Piece, new( sx * info.Size.x, 0, 0 ) ) );
			}
			return result;
		}
		int q = Math.Max( 0, QuarterOf( first.Piece.Rotation ) );
		float rise = info.Rise > 0 ? sx * info.Rise : 0, lift = 0;
		// Dragging a ramp back towards yourself builds the way up to it. With no room below, the run starts at the foot.
		if ( rise < 0 )
		{
			var below = first.Piece with { Position = first.Piece.Position + Turn( new( -info.Size.x, 0, -info.Rise ), q ) };
			if ( Sunk( course, below ) ) lift = info.Rise * Math.Abs( x );
		}
		for ( int j = 0; j <= Math.Abs( y ); j++ )
			for ( int i = 0; i <= Math.Abs( x ); i++ )
			{
				var p = first.Piece with { Position = first.Piece.Position + Turn( new( i * sx * info.Size.x, j * sy * info.Size.y, i * rise + lift ), q ) };
				if ( i + j == 0 ) result[0] = new( p );
				else result.Add( new( p ) );
			}
		return result;
	}

	/// <summary>Leave out the parts of a drag that cannot stand and keep the rest. Problem is set when nothing is left.</summary>
	public static Change Settle( Course course, IReadOnlyList<Spot> spots, IReadOnlyList<BBox> bodies, out string problem, bool[] keep = null )
	{
		problem = spots.Select( s => s.Problem ).FirstOrDefault( s => s != null );
		if ( problem == null )
		{
			var whole = Make( spots.Select( s => s.Piece ) );
			problem = course.Check( whole, bodies );
			if ( problem == null )
			{
				if ( keep != null ) Array.Fill( keep, true );
				return whole;
			}
		}
		var good = new List<Piece>();
		for ( int i = 0; i < spots.Count; i++ )
		{
			bool ok = spots[i].Problem == null && course.Check( spots[i].Change, bodies ) == null;
			if ( keep != null ) keep[i] = ok;
			if ( ok ) good.Add( spots[i].Piece );
		}
		if ( good.Count == 0 ) return null;
		var part = Make( good );
		var clash = course.Check( part, bodies );
		if ( clash == null ) problem = null;
		else
		{
			problem = clash;
			if ( keep != null ) Array.Fill( keep, false );
			return null;
		}
		return part;
	}
}
