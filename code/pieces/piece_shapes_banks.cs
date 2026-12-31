namespace Overshoot;

/// <summary>Surf banks, straight or bent.</summary>
public static partial class PieceShapes
{
	/// <summary>Corners of a <see cref="Track.Section"/>.</summary>
	const int FrontFoot = 0, BackFoot = 1, Crest = 2;

	static void Bank( Shell shell, Track track )
	{
		bool big = track.TwoSided ? track.Depth >= 300 : track.Depth > 150;
		float k = big ? 2 : 1;
		RidingFace( shell, track, FrontFoot, big );
		if ( track.TwoSided ) RidingFace( shell, track, BackFoot, big );
		else
		{
			var back = new Works { BayU = 50 * k, BayV = 125, Margin = big ? 8 : 5, Top = big ? 8 : 5, Depth = big ? 3 : 2, Bolt = track.Bent ? 0 : big ? 2.4f : 1.4f };
			for ( int i = 0; i < track.Slices; i++ ) Back( shell, track.Section( i ), track.Section( i + 1 ), back );
		}
		for ( int i = 0; i < track.Slices; i++ )
		{
			Vector3[] a = track.Section( i ), b = track.Section( i + 1 );
			Panel( shell, Kit.Frame, a[FrontFoot], b[FrontFoot], b[BackFoot], a[BackFoot] );
		}
		var web = new Works { BayU = big ? 100 : 500, BayV = big ? 125 : 500, Margin = big ? 9 : 6, Top = big ? 13 : 8, Depth = big ? 3 : 2, Bolt = big ? 2.4f : 1.8f };
		var (start, end) = (track.Section( 0 ), track.Section( track.Slices ));
		Cap( shell, start[FrontFoot], start[BackFoot], start[Crest], web );
		Cap( shell, end[BackFoot], end[FrontFoot], end[Crest], web );
	}

	/// <summary>The upright triangle that closes an end, with its left and right foot as seen from outside.</summary>
	static void Cap( Shell shell, Vector3 left, Vector3 right, Vector3 crest, Works works )
	{
		var wall = new Wall( left, right - left, Vector3.Up );
		Side( shell, wall, new[] { left, right, crest }.Select( p => V( Vector3.Dot( p - left, wall.Right ), p.z - left.z ) ).ToArray(), works );
	}

	static void Back( Shell shell, Vector3[] from, Vector3[] to, Works works )
	{
		var foot = from[BackFoot];
		var wall = new Wall( foot, (to[BackFoot] - foot).WithZ( 0 ), Vector3.Up );
		Side( shell, wall, new[] { foot, to[BackFoot], to[Crest], from[Crest] }.Select( p => V( Vector3.Dot( p - foot, wall.Right ), p.z - foot.z ) ).ToArray(), works );
	}

	/// <summary>Four corners that may not lie flat. They fold along the diagonal that stands out, like the collision does.</summary>
	static void Panel( Shell shell, Color32 tint, Vector3 a, Vector3 b, Vector3 c, Vector3 d )
	{
		float fold = Vector3.Dot( a + c - b - d, Shell.NormalOf( new[] { a, b, c, d } ) );
		if ( MathF.Abs( fold ) < .02f ) shell.Add( tint, a, b, c, d );
		else if ( fold > 0 )
		{
			shell.Add( tint, a, b, c );
			shell.Add( tint, a, c, d );
		}
		else
		{
			shell.Add( tint, b, c, d );
			shell.Add( tint, b, d, a );
		}
	}

	/// <summary>A flat part of a painted face: where one corner of it is, and which way the paint runs from there.</summary>
	readonly record struct Patch( Vector2 Corner, Vector3 At, Vector3 PerU, Vector3 PerV )
	{
		public Vector3 Place( Vector2 p ) => At + PerU * (p.x - Corner.x) + PerV * (p.y - Corner.y);
	}

	/// <summary>Painted flat, with U along the ride and V up the slope, then laid over every slice.</summary>
	static void RidingFace( Shell shell, Track track, int foot, bool big )
	{
		float y = track.Length / 2, x = track.TwoSided ? track.Depth / 4 : track.Depth / 2;
		// Seen from outside, up is up and U runs to the right. That is backwards along the ride on the front.
		int ahead = foot == FrontFoot ? -1 : 1;
		var deck = new Sheet();
		var patches = new List<Patch>();
		void Lay( Patch patch, params Vector2[] ring )
		{
			deck.Add( Kit.Marine, ring, patches.Count );
			patches.Add( patch );
		}
		for ( int i = 0; i < track.Slices; i++ )
		{
			Vector3[] from = track.Section( i ), to = track.Section( i + 1 );
			float u = ahead * (i * track.SliceLength - y), v = ahead * ((i + 1) * track.SliceLength - y);
			Vector2 a = V( u, -x ), b = V( v, -x ), c = V( v, x ), d = V( u, x );
			Vector3 low = (to[foot] - from[foot]) / (v - u), high = (to[Crest] - from[Crest]) / (v - u);
			Vector3 near = (from[Crest] - from[foot]) / (2 * x), far = (to[Crest] - to[foot]) / (2 * x);
			if ( track.Bend.Turn == 0 )
			{
				Lay( new( a, from[foot], low, near ), a, b, c, d );
				continue;
			}
			var outward = Vector3.Cross( low, near );
			if ( Vector3.Dot( from[foot] + to[Crest] - to[foot] - from[Crest], outward ) > 0 )
			{
				Lay( new( b, to[foot], low, far ), a, b, c );
				Lay( new( d, from[Crest], high, near ), a, c, d );
			}
			else
			{
				Lay( new( a, from[foot], low, near ), a, b, d );
				Lay( new( c, to[Crest], high, far ), b, c, d );
			}
		}
		PaintBank( deck, y, x, big );
		deck.Emit( shell, ( patch, p ) => patches[patch].Place( p ) );
	}

	static void PaintBank( Sheet deck, float y, float x, bool big )
	{
		float k = big ? 2 : 1;
		deck.Rect( MarineHigh, -y, 0, y, x );
		float side = big ? 19 : 10, lane = x - side, paint = big ? 13 : 7, shadow = big ? 5 : 3, tip = lane * (big ? 28 / 81f : .4f);
		foreach ( int s in new[] { -1, 1 } )
			foreach ( float p in big ? Row( 14, 44, y ) : Row( 12, 28, y ) )
			{
				deck.Chevron( Kit.Gap, s * (p + paint), s * shadow, s * tip, lane );
				deck.Chevron( Kit.Ivory, s * p, s * paint, s * tip, lane );
			}
		foreach ( int s in new[] { -1, 1 } )
		{
			deck.Rect( Kit.Gap, s * (y - 3 * k), -x, s * (y - 2 * k), x );
			deck.Rect( Kit.Steel, s * (y - 2 * k), -x, s * y, x );
		}
		Rails( deck, y, lane, lane + (big ? 3 : 2), x - (big ? 7 : 3), Kit.Amber );
	}

	static IEnumerable<(Vector3 A, Vector3 B)> BankEdges( Track track )
	{
		var sections = Enumerable.Range( 0, track.Slices + 1 ).Select( track.Section ).ToArray();
		foreach ( int corner in new[] { FrontFoot, BackFoot, Crest } )
			for ( int i = 0; i < track.Slices; i++ ) yield return (sections[i][corner], sections[i + 1][corner]);
		foreach ( var end in new[] { sections[0], sections[^1] } )
			for ( int i = 0; i < end.Length; i++ ) yield return (end[i], end[(i + 1) % end.Length]);
	}

	/// <summary>A flat slab with diagonal stripes, so it reads as somewhere not to go.</summary>
	static void HazardZone( Shell shell, Vector3 size )
	{
		float x = size.x / 2, y = size.y / 2, pitch = MathF.Max( 100, (x + y) / 8 );
		var top = new Sheet( Kit.Rubber, Rect( x, y, -y ) );
		for ( float at = -x - y; at < x + y; at += pitch )
			top.Paint( Kit.Lamp, V( at - y, -y ), V( at - y + pitch / 4, -y ), V( at + y + pitch / 4, y ), V( at + y, y ) );
		top.Emit( shell, p => new( p.x, p.y, size.z ) );
		Bottom( shell, Rect( x, y, -y ) );
	}
}
