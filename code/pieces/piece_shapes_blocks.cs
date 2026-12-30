namespace Overshoot;

/// <summary>More structures on the 50 inch grid. Ramps climb along +X.</summary>
public static partial class PieceShapes
{
	// ---- Curved ramps ----

	/// <summary>A ramp that starts level and steepens along a circle, with an optional ledge behind its lip.</summary>
	public readonly record struct Curve( float Radius, float EndDegrees, float Width, float Ledge, int Segments )
	{
		public float Run => Radius * MathF.Sin( EndDegrees * MathF.PI / 180 );
		public float Rise => Radius * (1 - MathF.Cos( EndDegrees * MathF.PI / 180 ));
		public Vector3 Size => new( Run + Ledge, Width, Rise );
		public float Chord => 2 * Radius * MathF.Sin( EndDegrees * MathF.PI / 360 / Segments );

		/// <summary>X and height of the riding surface at a segment's corner, from the middle of the part.</summary>
		public Vector2 Corner( int i )
		{
			float angle = EndDegrees * MathF.PI / 180 * i / Segments;
			return new( Radius * MathF.Sin( angle ) - Size.x / 2, Radius * (1 - MathF.Cos( angle )) );
		}
	}

	public static readonly Curve QuarterPipeCurve = new( Radius: 150, EndDegrees: 90, Width: 200, Ledge: 50, Segments: 12 );
	/// <summary>The angle and radius that turn a 100 inch run into a 50 inch rise.</summary>
	public static readonly Curve KickerCurve = new( Radius: 125, EndDegrees: 53.130102f, Width: 100, Ledge: 0, Segments: 8 );

	public static Facets QuarterPipe() => Curved( QuarterPipeCurve, chevrons: new[] { 34f, 82, 130, 178 } );
	public static Facets Kicker() => Curved( KickerCurve, chevrons: new[] { 18f, 48, 78 } );

	static Facets Curved( Curve curve, float[] chevrons )
	{
		var shell = new Shell();
		float back = curve.Size.x / 2, y = curve.Width / 2, chord = curve.Chord, length = chord * curve.Segments;
		bool wide = curve.Width > 150;

		// Painted flat along the arc, then bent. Every segment is one facet.
		var deck = new Sheet();
		for ( int i = 0; i < curve.Segments; i++ )
			deck.Add( i >= curve.Segments / 2 ? MarineHigh : Kit.Marine, new[] { V( i * chord, -y ), V( (i + 1) * chord, -y ), V( (i + 1) * chord, y ), V( i * chord, y ) }, i );
		float lane = y - (wide ? 24 : 16), paint = wide ? 10 : 7, tip = wide ? 22 : 13;
		foreach ( float at in chevrons )
		{
			deck.Chevron( Kit.Gap, at + paint, 3, tip, lane );
			deck.Chevron( Kit.Ivory, at, paint, tip, lane );
		}
		deck.Rect( Kit.Steel, 0, -y, 4, y );
		deck.Rect( Kit.Steel, length - 5, -y, length, y );
		foreach ( int s in new[] { -1, 1 } )
		{
			deck.Rect( Kit.Gap, 0, s * (y - 12), length, s * (y - 10) );
			deck.Rect( Kit.Amber, 0, s * (y - 10), length, s * (y - 3) );
			deck.Rect( Kit.Steel, 0, s * (y - 3), length, s * y );
		}
		deck.Emit( shell, ( i, p ) =>
		{
			var on = Vector2.Lerp( curve.Corner( i ), curve.Corner( i + 1 ), p.x / chord - i );
			return new( on.x, p.y, on.y );
		} );

		for ( int i = 0; i < curve.Segments; i++ ) Web( shell, curve.Corner( i ), curve.Corner( i + 1 ), y, rib: i % 3 == 2 );
		if ( curve.Ledge > 0 )
		{
			var lip = curve.Corner( curve.Segments );
			Web( shell, lip, V( back, lip.y ), y, rib: false );
			var ledge = new Sheet( Kit.Plate, V( lip.x, -y ), V( back, -y ), V( back, y ), V( lip.x, y ) );
			ledge.Rect( Kit.Steel, lip.x, -y, lip.x + 6, y );
			ledge.Rect( Kit.Gap, lip.x + 6, -y, lip.x + 8, y );
			ledge.Rect( Kit.Steel, back - 4, -y, back, y );
			ledge.Emit( shell, p => new( p.x, p.y, lip.y ) );
		}
		Side( shell, new Wall( new( back, 0, 0 ), Vector3.Left, Vector3.Up ), Rect( y, curve.Rise ), new Works { BayU = 50, BayV = 75, Margin = 5, Top = 5, Depth = 2, Bolt = 1.3f } );
		Bottom( shell, Rect( back, y, -y ) );
		return shell.Finish();
	}

	/// <summary>One upright slice of both sides under a curve.</summary>
	static void Web( Shell shell, Vector2 from, Vector2 to, float y, bool rib )
	{
		const float sill = 6, seam = 1.5f, edge = 4;
		foreach ( int s in new[] { -1, 1 } )
		{
			var wall = new Wall( new( 0, s * y, 0 ), Vector3.Forward * -s, Vector3.Up );
			Vector2 low = V( -s * from.x, from.y ), high = V( -s * to.x, to.y );
			var outline = new List<Vector2> { V( low.x, 0 ), V( high.x, 0 ), high };
			if ( from.y > .01f ) outline.Add( low );
			var sheet = new Sheet( Kit.Marine, outline.ToArray() );
			if ( rib ) sheet.Rect( Kit.Frame, high.x + s * 3, 0, high.x, 1000 );
			var (left, right) = s < 0 ? (low, high) : (high, low);
			sheet.Edge( Kit.Frame, right, left, edge + seam );
			sheet.Edge( Kit.Steel, right, left, edge );
			sheet.Rect( Kit.Frame, left.x, 0, right.x, sill );
			sheet.Edge( Kit.Steel, right, left, edge * .5f );
			sheet.Emit( shell, p => wall.At( p ) );
		}
	}

	// ---- Corner ramp ----

	public static readonly Vector3 CornerRampSize = new( 150, 150, 75 );

	/// <summary>Joins two long ramps round an outside corner. It climbs along +X and +Y to one high corner.</summary>
	public static Facets CornerRamp()
	{
		var shell = new Shell();
		float half = CornerRampSize.x / 2, rise = CornerRampSize.z;
		var works = new Works { BayU = 500, BayV = 500, Margin = 6, Top = 7, Depth = 2, Bolt = 1.6f };
		Side( shell, new Wall( new( half, 0, 0 ), Vector3.Left, Vector3.Up ), new[] { V( -half, 0 ), V( half, 0 ), V( half, rise ) }, works );
		Side( shell, new Wall( new( 0, half, 0 ), Vector3.Backward, Vector3.Up ), new[] { V( -half, 0 ), V( half, 0 ), V( -half, rise ) }, works );
		Bottom( shell, Rect( half, half, -half ) );
		float Height( float along ) => (along + half) / (2 * half) * rise;

		// Both slopes are painted looking uphill. The hip is on the right of one and on the left of the other.
		var forward = Slope( half, hipOnRight: true );
		forward.Emit( shell, p => new( p.x, p.y, Height( p.x ) ) );
		var leftward = Slope( half, hipOnRight: false );
		leftward.Emit( shell, p => new( -p.y, p.x, Height( p.x ) ) );
		return shell.Finish();
	}

	static Sheet Slope( float half, bool hipOnRight )
	{
		int s = hipOnRight ? 1 : -1;
		var deck = new Sheet( Kit.Frame, V( -half, -s * half ), V( half, s * half ), V( -half, s * half ) );
		foreach ( float at in new[] { -58f, -24 } )
		{
			deck.Chevron( Kit.Gap, at + 7, 3, 14, 34, s * 36 );
			deck.Chevron( Kit.Ivory, at, 7, 14, 34, s * 36 );
		}
		deck.Rect( Kit.Steel, -half, -half, -half + 4, half );
		deck.Rect( Kit.Gap, -half + 4, -half, -half + 6, half );
		Vector2 foot = V( -half, -s * half ), top = V( half, s * half );
		var (a, b) = hipOnRight ? (foot, top) : (top, foot);
		deck.Edge( Kit.Gap, a, b, 11 );
		deck.Edge( Kit.Amber, a, b, 9 );
		deck.Edge( Kit.Steel, a, b, 3 );
		return deck;
	}

	// ---- Straight structures ----

	public static readonly Vector3 PillarSize = new( 50, 50, 200 ), BeamSize = new( 200, 25, 25 ), WallSize = new( 200, 25, 100 ), SmallDeckSize = new( 100, 100, 25 );

	public static Facets Pillar()
	{
		const float cap = 14, taper = 9;
		var shell = new Shell();
		var flange = Sheet.Clipped( Rect( 25, 25, -25 ), 6 );
		var column = Sheet.Clipped( Rect( 17, 17, -17 ), 9 );
		float top = PillarSize.z;
		Prism( shell, Kit.Frame, Kit.Steel, flange, 0, cap );
		Prism( shell, Kit.Steel, Kit.Steel, flange, column, cap, cap + taper );
		float low = cap + taper, high = top - cap - taper;
		Prism( shell, Kit.Marine, Kit.Marine, column, low, high );
		Prism( shell, Kit.Steel, Kit.Frame, column, flange, high, high + taper );
		Prism( shell, Kit.Frame, Kit.Plate, flange, top - cap, top );
		return shell.Finish();
	}

	/// <summary>A narrow line to balance along.</summary>
	public static Facets Beam()
	{
		var shell = new Shell();
		float x = BeamSize.x / 2, y = BeamSize.y / 2;
		Box( shell, BeamSize, new Works { BayU = 50, BayV = 50, Margin = 4, Top = 4, Depth = 1.6f, Bolt = 0 } );
		var deck = new Sheet( Kit.Plate, Rect( x, y, -y ) );
		for ( float at = -x + 12; at < x - 20; at += 25 ) deck.Chevron( Kit.Ivory, at, 4, 6, 5.5f );
		Rails( deck, x, 6.5f, 7.5f, 10.5f, Kit.Amber );
		foreach ( int s in new[] { -1, 1 } ) deck.Rect( Kit.Steel, s * (x - 4), -y, s * x, y );
		deck.Emit( shell, p => new( p.x, p.y, BeamSize.z ) );
		return shell.Finish();
	}

	public static Facets WallPanel()
	{
		var shell = new Shell();
		float x = WallSize.x / 2, y = WallSize.y / 2;
		Box( shell, WallSize, new Works { BayU = 100, BayV = 50, Margin = 6, Top = 7, Depth = 2.4f, Bolt = 1.6f } );
		var cap = new Sheet( Kit.Plate, Rect( x, y, -y ) );
		Rails( cap, x, 7, 8, 10.5f, Kit.Amber );
		cap.Emit( shell, p => new( p.x, p.y, WallSize.z ) );
		return shell.Finish();
	}

	public static Facets SmallDeck()
	{
		var shell = new Shell();
		float half = SmallDeckSize.x / 2;
		Box( shell, SmallDeckSize, new Works { BayU = 50, BayV = 50, Margin = 5, Top = 5, Depth = 2, Bolt = 1.2f } );
		var deck = new Sheet( Kit.Steel, Rect( half, half, -half ) );
		deck.Rect( Kit.Gap, -46, -46, 46, 46 );
		deck.Rect( Kit.Marine, -44, -44, 44, 44 );
		deck.Rect( Kit.Gap, -36, -36, 36, 36 );
		foreach ( int i in new[] { -1, 1 } )
			foreach ( int j in new[] { -1, 1 } )
			{
				deck.Rect( i == j ? Kit.Plate : Facets.Shade( Kit.Plate, 6 ), i * .5f, j * .5f, i * 35, j * 35 );
				deck.Rect( Kit.Ivory, i * 30, j * 30, i * 18, j * 26.5f );
				deck.Rect( Kit.Ivory, i * 30, j * 30, i * 26.5f, j * 18 );
			}
		deck.Emit( shell, p => new( p.x, p.y, SmallDeckSize.z ) );
		return shell.Finish();
	}

	// ---- Checkpoint arch ----

	public const float GateOpening = 200, GateHeight = 175;
	const float GatePost = 25;

	static Color32 SignalOf( bool reached ) => reached ? Kit.Mint : Kit.Lamp;

	public static Facets CheckpointGate( bool reached )
	{
		var gate = new Facets();
		const float header = 30, half = GateOpening / 2 + GatePost / 2;
		var bays = new Works { BayU = 50, BayV = 50, Margin = 4, Top = 4, Depth = 1.6f, Bolt = 1.1f };
		foreach ( int side in new[] { -1, 1 } )
			Put( gate, new( 0, side * half, 0 ), shell => Post( shell, GateHeight - header ) );
		Put( gate, new( 0, 0, GateHeight - header ), shell =>
		{
			var size = new Vector3( GatePost, GateOpening + GatePost * 2, header );
			Box( shell, size, bays );
			shell.Add( Kit.Steel, Rect( size.x / 2, size.y / 2, -size.y / 2 ).Select( p => new Vector3( p.x, p.y, size.z ) ).ToArray() );
		} );
		foreach ( int face in new[] { -1, 1 } )
			Put( gate, Vector3.Zero, shell => Sign( shell, face, GateHeight - header / 2, reached ) );
		return gate;
	}

	static void Post( Shell shell, float height )
	{
		const float half = GatePost / 2;
		foreach ( var (normal, right) in new[] { (Vector3.Forward, Vector3.Left), (Vector3.Backward, Vector3.Right), (Vector3.Left, Vector3.Backward), (Vector3.Right, Vector3.Forward) } )
		{
			var sheet = new Sheet( Kit.Marine, Rect( half, height ) );
			sheet.Rect( Kit.Frame, -half, 0, half, 12 );
			sheet.Rect( Kit.Steel, -half, 12, half, 14 );
			sheet.Rect( Kit.Steel, -half, 0, -half + 2, height );
			sheet.Rect( Kit.Steel, half - 2, 0, half, height );
			sheet.Emit( shell, p => new Wall( normal * half, right, Vector3.Up ).At( p ) );
		}
		Bottom( shell, Rect( half, half, -half ) );
		shell.Add( Kit.Frame, Rect( half, half, -half ).Select( p => new Vector3( p.x, p.y, height ) ).ToArray() );
	}

	/// <summary>A lit board on one face of the header, with arrows that point down into the opening.</summary>
	static void Sign( Shell shell, int face, float middle, bool reached )
	{
		const float half = 92, tall = 11, proud = 1.6f;
		var wall = new Wall( new( face * GatePost / 2, 0, middle ), Vector3.Left * face, Vector3.Up );
		var board = Sheet.Clipped( Rect( half, tall, -tall ), 5 );
		var sheet = new Sheet( Kit.Rubber, board );
		for ( int i = -3; i <= 3; i++ )
		{
			float x = i * 25;
			var tint = i % 2 == 0 ? SignalOf( reached ) : Kit.Ivory;
			sheet.Paint( tint, V( x - 9, 6 ), V( x, -1 ), V( x, -7 ), V( x - 9, 0 ) );
			sheet.Paint( tint, V( x, -1 ), V( x + 9, 6 ), V( x + 9, 0 ), V( x, -7 ) );
		}
		sheet.Emit( shell, p => wall.At( p, -proud ) );
		for ( int i = 0; i < board.Length; i++ )
		{
			int j = (i + 1) % board.Length;
			shell.Add( Kit.Steel, wall.At( board[i] ), wall.At( board[j] ), wall.At( board[j], -proud ), wall.At( board[i], -proud ) );
		}
	}

	/// <summary>Draw something around its own origin and stand it here.</summary>
	static void Put( Facets into, Vector3 at, Action<Shell> draw )
	{
		var shell = new Shell();
		draw( shell );
		foreach ( var v in shell.Finish().Vertices ) into.Vertices.Add( v with { Position = v.Position + at } );
	}
}
