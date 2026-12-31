namespace Overshoot;

/// <summary>Every part's drawn shape, in local inches. Riding faces lie exactly on the collision hulls and all paint on
/// them is coplanar. Side detail is recessed, so parts that touch never fight over a surface.</summary>
public static partial class PieceShapes
{
	static readonly Color32 Teal = new( 55, 170, 147, 255 );
	static readonly Color32 MarineHigh = Facets.Shade( Kit.Marine, 15 );
	static Vector2 V( float x, float y ) => new( x, y );

	/// <summary>The jump, launch and strip tops sit low so that feet do not sink into them.</summary>
	public const float StripTop = 2, PadTop = 2.8f;

	public static Facets Make( PieceInfo info )
	{
		var shell = new Shell();
		var size = info.Size;
		switch ( info.Kind )
		{
			case PieceKind.Block:
			case PieceKind.HalfBlock: Block( shell, size ); break;
			case PieceKind.SmallDeck:
			case PieceKind.Deck: Deck( shell, size ); break;
			case PieceKind.Wedge:
			case PieceKind.LongRamp: Ramp( shell, size ); break;
			case PieceKind.SmallBank:
			case PieceKind.SurfBank:
			case PieceKind.SurfRamp: Bank( shell, info.Track ); break;
			case PieceKind.ResetZone: HazardZone( shell, size ); break;
			case PieceKind.QuarterPipe:
			case PieceKind.Kicker: Curved( shell, info.Curve.Value ); break;
			case PieceKind.CornerRamp: CornerRamp( shell, size ); break;
			case PieceKind.Wall: WallPanel( shell, size ); break;
			case PieceKind.Pillar: Pillar( shell, size ); break;
			case PieceKind.Beam: Beam( shell, size ); break;
			case PieceKind.BoostStrip: return Strip( size );
			case PieceKind.BoostStripAnyWay: return StripAnyWay( size );
			case PieceKind.JumpPad: return Stretched( Jump, info );
			case PieceKind.LaunchPad: return Stretched( Launch, info );
			case PieceKind.LaunchPadAnyWay: return Stretched( LaunchAnyWay, info );
			case PieceKind.Rebound: Rebound( shell, size ); break;
			case PieceKind.StartFlag: StartFlag( shell ); break;
			case PieceKind.CheckpointFlag: WaitingCheckpointFlag( shell ); break;
			case PieceKind.FinishFlag: FinishFlag( shell ); break;
			default: throw new ArgumentOutOfRangeException( nameof( info ), info.Kind, "Imported models have no drawn shape" );
		}
		return shell.Finish();
	}

	// ---- Shared construction ----

	/// <summary>How the recessed steelwork on a side is laid out.</summary>
	struct Works
	{
		public float BayU, BayV, Margin, Top, Depth, Bolt;
	}

	/// <summary>A frame with recessed marine bays. Nothing stands proud of the face.</summary>
	static void Side( Shell shell, Wall wall, Vector2[] outline, Works works )
	{
		var sheet = new Sheet( Kit.Frame, outline );
		var open = outline;
		for ( int i = 0; i < outline.Length && open != null; i++ )
		{
			var a = outline[i];
			var b = outline[(i + 1) % outline.Length];
			var way = (b - a).Normal;
			var n = new Vector2( way.y, -way.x );
			bool top = n.y > .2f;
			if ( top ) sheet.Edge( Kit.Steel, a, b, works.Top * .75f );
			open = Sheet.Split( open, n, Vector2.Dot( n, a ) - (top ? works.Top : works.Margin) ).Inside;
		}
		if ( open != null )
		{
			float left = outline.Min( p => p.x ), right = outline.Max( p => p.x );
			float low = outline.Min( p => p.y ), high = outline.Max( p => p.y );
			int across = Shares( right - left, works.BayU ), rows = Shares( high - low, works.BayV );
			float du = (right - left) / across, dv = (high - low) / rows, strut = works.Margin * .6f;
			for ( int i = 0; i < across; i++ )
				for ( int j = 0; j < rows; j++ )
				{
					var bay = open;
					void Keep( Vector2 n, float d ) => bay = bay == null ? null : Sheet.Split( bay, n, d ).Inside;
					if ( i > 0 ) Keep( V( -1, 0 ), -(left + du * i + strut) );
					if ( i < across - 1 ) Keep( V( 1, 0 ), left + du * (i + 1) - strut );
					if ( j > 0 ) Keep( V( 0, -1 ), -(low + dv * j + strut) );
					if ( j < rows - 1 ) Keep( V( 0, 1 ), low + dv * (j + 1) - strut );
					if ( bay == null || bay.Max( p => p.x ) - bay.Min( p => p.x ) < 9 || bay.Max( p => p.y ) - bay.Min( p => p.y ) < 6 ) continue;
					var hole = Sheet.Clipped( bay, works.Margin * .8f );
					var bed = Sheet.Shrunk( hole, works.Depth );
					if ( bed == null ) continue;
					sheet.Hole( hole );
					Recess( shell, wall, bay, hole, bed, works );
				}
		}
		sheet.Emit( shell, p => wall.At( p ) );
	}

	static void Recess( Shell shell, Wall wall, Vector2[] bay, Vector2[] hole, Vector2[] bed, Works works )
	{
		for ( int i = 0; i < hole.Length; i++ )
		{
			int j = (i + 1) % hole.Length;
			var way = (hole[j] - hole[i]).Normal;
			// The sill catches the light. The other lips read as a dark seam.
			shell.Add( way.x > .5f ? Kit.Plate : Kit.Gap, wall.At( hole[i] ), wall.At( hole[j] ), wall.At( bed[j], works.Depth ), wall.At( bed[i], works.Depth ) );
		}
		shell.Add( Kit.Marine, bed.Select( p => wall.At( p, works.Depth ) ).ToArray() );
		float height = bed.Max( p => p.y ) - bed.Min( p => p.y );
		var corners = works.Bolt > 0 ? Sheet.Shrunk( bay, works.Depth + works.Margin * .45f + works.Bolt ) : null;
		if ( corners == null || corners.Length > 5 || height < works.Bolt * 8 ) return;
		foreach ( var p in corners ) Bolt( shell, wall, p, works.Bolt, works.Depth, works.Depth * .35f );
	}

	/// <summary>A raised convex plate standing on a face or in a recess.</summary>
	static void Boss( Shell shell, Wall wall, float from, float to, Color32 side, Color32 top, params Vector2[] ring )
	{
		for ( int i = 0; i < ring.Length; i++ )
		{
			int j = (i + 1) % ring.Length;
			shell.Add( side, wall.At( ring[i], from ), wall.At( ring[j], from ), wall.At( ring[j], to ), wall.At( ring[i], to ) );
		}
		shell.Add( top, ring.Select( p => wall.At( p, to ) ).ToArray() );
	}

	static Vector2[] Circle( Vector2 at, float radius, int sides, float phase = 0 ) =>
		Enumerable.Range( 0, sides ).Select( i => at + V( MathF.Cos( (i + phase) * MathF.Tau / sides ), MathF.Sin( (i + phase) * MathF.Tau / sides ) ) * radius ).ToArray();

	static void Bolt( Shell shell, Wall wall, Vector2 at, float radius, float from, float to ) =>
		Boss( shell, wall, from, to, Kit.Frame, Kit.Steel, Circle( at, radius, 6 ) );

	static Vector2[] Rect( float x, float y, float z = 0 ) => new[] { V( -x, z ), V( x, z ), V( x, y ), V( -x, y ) };

	static void Bottom( Shell shell, Vector2[] ring ) => shell.Add( Kit.Frame, ring.Reverse().Select( p => new Vector3( p.x, p.y, 0 ) ).ToArray() );

	static void Box( Shell shell, Vector3 size, Works works )
	{
		float x = size.x / 2, y = size.y / 2;
		Side( shell, new Wall( new( 0, -y, 0 ), Vector3.Forward, Vector3.Up ), Rect( x, size.z ), works );
		Side( shell, new Wall( new( 0, y, 0 ), Vector3.Backward, Vector3.Up ), Rect( x, size.z ), works );
		Side( shell, new Wall( new( x, 0, 0 ), Vector3.Left, Vector3.Up ), Rect( y, size.z ), works );
		Side( shell, new Wall( new( -x, 0, 0 ), Vector3.Right, Vector3.Up ), Rect( y, size.z ), works );
		Bottom( shell, Rect( x, y, -y ) );
	}

	// ---- Structures ----

	static void Block( Shell shell, Vector3 size )
	{
		Box( shell, size, new Works { BayU = 50, BayV = 50, Margin = 5, Top = 5, Depth = 2, Bolt = 1.3f } );
		if ( MathF.Min( size.x, size.y ) > 50 ) DeckTop( shell, size );
		else Grates( shell, size );
	}

	static void Grates( Shell shell, Vector3 size )
	{
		var grate = new Sheet( Kit.Plate, Rect( 25, 25, -25 ) );
		foreach ( int x in new[] { -13, -4, 5, 14 } ) grate.Rect( Kit.Frame, x - 1, -18, x, 18 );
		foreach ( int s in new[] { -1, 1 } )
		{
			grate.Rect( Kit.Gap, s * 21, -18, s * 22, 18 );
			grate.Rect( Kit.Steel, s * 22, -18, s * 25, 18 );
		}
		Rails( grate, 25, 18, 19, 22, Kit.Marine );
		foreach ( float x in Squares( size.x ) )
			foreach ( float y in Squares( size.y ) )
				grate.Emit( shell, p => new Vector3( x + p.x, y + p.y, size.z ) );
	}

	/// <summary>The middle of every grid square along a side.</summary>
	static IEnumerable<float> Squares( float side )
	{
		for ( float at = (Placing.Grid - side) / 2; at < side / 2; at += Placing.Grid ) yield return at;
	}

	/// <summary>How many equal shares of about this length a side divides into. Long sides get longer shares, which
	/// keeps the largest parts cheap to draw and calm to look at.</summary>
	static int Shares( float side, float share )
	{
		const int most = 6;
		while ( side / share > most ) share *= 2;
		return Math.Max( 1, (int)MathF.Round( side / share ) );
	}

	/// <summary>The middles of those shares.</summary>
	static float[] Spread( float side, float share )
	{
		int count = Shares( side, share );
		return Enumerable.Range( 0, count ).Select( i => ((i + .5f) / count - .5f) * side ).ToArray();
	}

	/// <summary>Where arrows start along a run, one every pitch from the first for as long as they fit.</summary>
	static float[] Row( float first, float pitch, float end ) =>
		Enumerable.Range( 0, Math.Max( 1, (int)((end - first) / pitch) ) ).Select( i => first + i * pitch ).ToArray();

	/// <summary>Seam, coloured line and steel edge along both long sides.</summary>
	static void Rails( Sheet deck, float end, float seam, float line, float steel, Color32 tint )
	{
		foreach ( int s in new[] { -1, 1 } )
		{
			deck.Rect( Kit.Gap, -end, s * seam, end, s * line );
			deck.Rect( tint, -end, s * line, end, s * steel );
			deck.Rect( Kit.Steel, -end, s * steel, end, s * 1000 );
		}
	}

	/// <summary>How a deck's painted border steps in from its edge, and the corner marks inside it.</summary>
	readonly record struct Border( float Seam, float Line, float Lip, float Tiles, float Mark, float MarkLength, float MarkWidth );
	static readonly Border wideBorder = new( 5, 7, 16, 18, 26, 18, 4 ), narrowBorder = new( 4, 6, 14, 15, 20, 12, 3.5f );

	static void Deck( Shell shell, Vector3 size )
	{
		Box( shell, size, new Works { BayU = 50, BayV = 50, Margin = 5, Top = 5, Depth = 2, Bolt = 1.2f } );
		DeckTop( shell, size );
	}

	static void DeckTop( Shell shell, Vector3 size )
	{
		float x = size.x / 2, y = size.y / 2, narrowest = MathF.Min( x, y );
		var border = narrowest >= 75 ? wideBorder : narrowBorder;
		var deck = new Sheet( Kit.Steel, Rect( x, y, -y ) );
		void Inset( Color32 tint, float by ) => deck.Rect( tint, by - x, by - y, x - by, y - by );
		Inset( Kit.Gap, border.Seam );
		Inset( Kit.Marine, border.Line );
		Inset( Kit.Gap, border.Lip );
		const float joint = 1;
		var pale = Facets.Shade( Kit.Plate, 6 );
		int columns = Shares( size.x, 50 ), rows = Shares( size.y, 50 );
		float wide = (size.x - 2 * border.Tiles + joint) / columns, deep = (size.y - 2 * border.Tiles + joint) / rows;
		for ( int i = 0; i < columns; i++ )
			for ( int j = 0; j < rows; j++ )
			{
				float left = border.Tiles - x + i * wide, low = border.Tiles - y + j * deep;
				deck.Rect( (i + j) % 2 == 0 ? Kit.Plate : pale, left, low, left + wide - joint, low + deep - joint );
			}
		if ( narrowest >= 50 )
			foreach ( int s in new[] { -1, 1 } )
				foreach ( int t in new[] { -1, 1 } )
				{
					float a = x - border.Mark, b = y - border.Mark;
					deck.Rect( Kit.Ivory, s * a, t * b, s * (a - border.MarkLength), t * (b - border.MarkWidth) );
					deck.Rect( Kit.Ivory, s * a, t * b, s * (a - border.MarkWidth), t * (b - border.MarkLength) );
				}
		deck.Emit( shell, p => new Vector3( p.x, p.y, size.z ) );
	}

	/// <summary>Both webs, the tall back and the floor of anything that climbs along +X.</summary>
	static void Underside( Shell shell, Vector3 size, Works web, Works back )
	{
		float x = size.x / 2, y = size.y / 2;
		Side( shell, new Wall( new( 0, -y, 0 ), Vector3.Forward, Vector3.Up ), new[] { V( -x, 0 ), V( x, 0 ), V( x, size.z ) }, web );
		Side( shell, new Wall( new( 0, y, 0 ), Vector3.Backward, Vector3.Up ), new[] { V( -x, 0 ), V( x, 0 ), V( -x, size.z ) }, web );
		Side( shell, new Wall( new( x, 0, 0 ), Vector3.Left, Vector3.Up ), Rect( y, size.z ), back );
		Bottom( shell, Rect( x, y, -y ) );
	}

	static void Ramp( Shell shell, Vector3 size )
	{
		bool wide = size.y > 60;
		float x = size.x / 2, y = size.y / 2;
		var web = new Works { BayU = 500, BayV = 500, Margin = wide ? 6 : 4, Top = wide ? 7 : 4.5f, Depth = 2, Bolt = wide ? 1.6f : 0 };
		var back = new Works { BayU = 50, BayV = 500, Margin = 5, Top = 5, Depth = 2, Bolt = 1.3f };
		Underside( shell, size, web, back );

		var deck = new Sheet( Kit.Frame, Rect( x, y, -y ) );
		float toe = wide ? 4 : 3, seam = wide ? 2 : 1, side = wide ? 10 : 7;
		deck.Rect( Kit.Steel, -x, -y, -x + toe, y );
		deck.Rect( Kit.Gap, -x + toe, -y, -x + toe + seam, y );
		float paint = wide ? 7 : 4, tip = wide ? 16 : 8;
		var lanes = Spread( size.y - 2 * side, 100 );
		float lane = (y - side) / lanes.Length;
		foreach ( float p in wide ? Row( 19 - x, 32, x ) : Row( 10 - x, 16, x ) )
			foreach ( float middle in lanes )
			{
				deck.Chevron( Kit.Gap, p + paint, wide ? 3 : 2, tip, lane, middle );
				deck.Chevron( Kit.Ivory, p, paint, tip, lane, middle );
			}
		deck.Rect( Kit.Gap, x - toe - seam, -y, x - toe, y );
		deck.Rect( Kit.Steel, x - toe, -y, x, y );
		Rails( deck, x, y - side, y - side + seam, y - 3, Kit.Amber );
		float slope = size.z / size.x;
		deck.Emit( shell, p => new Vector3( p.x, p.y, (p.x + x) * slope ) );
	}

	// ---- Pads ----

	/// <summary>A low plate with a bevelled steel lip. Returns the deck at the given height, ready for paint.</summary>
	static Sheet Plate( Shell shell, float half, float cut, float bevel, float top, Color32 tint )
	{
		var outer = Sheet.Clipped( Rect( half, half, -half ), cut );
		var inner = Sheet.Shrunk( outer, bevel );
		var floor = new Wall( Vector3.Zero, Vector3.Forward, Vector3.Left );
		float shoulder = top * .5f;
		for ( int i = 0; i < outer.Length; i++ )
		{
			int j = (i + 1) % outer.Length;
			shell.Add( Kit.Frame, floor.At( outer[i] ), floor.At( outer[j] ), floor.At( outer[j], -shoulder ), floor.At( outer[i], -shoulder ) );
			shell.Add( Kit.Steel, floor.At( outer[i], -shoulder ), floor.At( outer[j], -shoulder ), floor.At( inner[j], -top ), floor.At( inner[i], -top ) );
		}
		Bottom( shell, outer );
		return new Sheet( tint, inner );
	}

	static Wall Level( float z ) => new( Vector3.Up * z, Vector3.Forward, Vector3.Left );

	/// <summary>Drawn at standard size, then stretched.</summary>
	static Facets Stretched( Action<Shell, Vector3> draw, PieceInfo info )
	{
		var standard = PieceInfo.Of( info.Kind ).Size;
		var shell = new Shell();
		draw( shell, standard );
		var skin = shell.Finish();
		if ( info.Size != standard ) skin.Stretch( info.Size / standard );
		return skin;
	}

	const float StripWidth = 60, ArrowPitch = 100 / 3f, CrossPitch = 100;

	/// <summary>As many whole motifs as fit at the strip's own width, then stretched to its exact size.</summary>
	static Facets StripOf( Action<Shell, int> draw, float pitch, Vector3 size )
	{
		float scale = size.y / StripWidth;
		int motifs = Math.Max( 1, (int)MathF.Round( size.x / (pitch * scale) ) );
		var shell = new Shell();
		draw( shell, motifs );
		var skin = shell.Finish();
		var by = new Vector3( size.x / (motifs * pitch), scale, 1 );
		if ( by != Vector3.One ) skin.Stretch( by );
		return skin;
	}

	/// <summary>Whole arrows with matching ends, so a row reads as one painted track.</summary>
	static Facets Strip( Vector3 size ) => StripOf( Arrows, ArrowPitch, size );
	static Facets StripAnyWay( Vector3 size ) => StripOf( Crosses, CrossPitch, size );

	static void Arrows( Shell shell, int count )
	{
		float x = count * ArrowPitch / 2, lip = StripWidth / 2 - StripLip;
		var deck = new Sheet( Kit.Rubber, Rect( x, lip, -lip ) );
		for ( int i = 0; i < count; i++ )
		{
			float p = -x + 3.2f + i * ArrowPitch;
			deck.Chevron( Teal, p, 2, 14, 18 );
			deck.Chevron( Kit.Mint, p + 2, 10.5f, 14, 18 );
		}
		foreach ( int s in new[] { -1, 1 } )
		{
			deck.Rect( Kit.Frame, -x, s * 18, x, s * 19.4f );
			deck.Rect( Kit.Steel, -x, s * 19.4f, x, s * 21 );
			deck.Rect( Kit.Marine, -x, s * 21, x, s * lip );
			for ( int i = 0; i < count; i++ )
			{
				float p = -x + 5 + i * ArrowPitch;
				void Dash( float from, float to, Color32 tint ) =>
					deck.Paint( tint, V( p + from, s * 26.6f ), V( p + to, s * 26.6f ), V( p + to + 2.5f, s * 23 ), V( p + from + 2.5f, s * 23 ) );
				Dash( 0, 3, Teal );
				Dash( 5, 9, Teal );
				Dash( 11, 22, Kit.Mint );
			}
		}
		StripBody( shell, deck, x );
	}

	/// <summary>A stroke like <see cref="Sheet.Chevron"/> that points away from a centre in any direction.</summary>
	static void ArrowOut( Sheet deck, Color32 tint, Vector2 centre, Vector2 way, float tip, float lead, float width, float half )
	{
		var across = V( -way.y, way.x );
		foreach ( int s in new[] { -1, 1 } )
		{
			var point = centre + way * tip;
			var arm = point - way * lead + across * (s * half);
			deck.Paint( tint, arm, point, point - way * width, arm - way * width );
		}
	}

	static readonly Vector2[] compass = { V( 1, 0 ), V( 0, 1 ), V( -1, 0 ), V( 0, -1 ) };

	/// <summary>Arrows out to every side: it pushes whichever way you are already going.</summary>
	static void Crosses( Shell shell, int count )
	{
		float x = count * CrossPitch / 2, lip = StripWidth / 2 - StripLip;
		var deck = new Sheet( Kit.Rubber, Rect( x, lip, -lip ) );
		foreach ( int s in new[] { -1, 1 } ) deck.Rect( Kit.Steel, -x, s * (lip - 1.6f), x, s * lip );
		for ( int i = 0; i < count; i++ )
		{
			var centre = V( -x + (i + .5f) * CrossPitch, 0 );
			deck.Paint( Kit.Mint, compass.Select( way => centre + way * 5 ).ToArray() );
			foreach ( var way in compass )
				ArrowOut( deck, Kit.Mint, centre, way, way.x == 0 ? 25 : 38, 9, 8, 13 );
		}
		StripBody( shell, deck, x );
	}

	const float StripLip = 1.4f;

	static void StripBody( Shell shell, Sheet deck, float x )
	{
		const float y = StripWidth / 2, lip = y - StripLip;
		deck.Emit( shell, p => new Vector3( p.x, p.y, StripTop ) );
		var end = new[] { V( -y, 0 ), V( y, 0 ), V( y, 1 ), V( lip, StripTop ), V( -lip, StripTop ), V( -y, 1 ) };
		foreach ( int s in new[] { -1, 1 } )
		{
			var side = new Wall( Vector3.Zero, Vector3.Forward * s, Vector3.Up );
			// Depth runs into the part, so the outer edge is at minus Y.
			shell.Add( Kit.Frame, side.At( V( -x, 0 ), -y ), side.At( V( x, 0 ), -y ), side.At( V( x, 1 ), -y ), side.At( V( -x, 1 ), -y ) );
			shell.Add( Kit.Steel, side.At( V( -x, 1 ), -y ), side.At( V( x, 1 ), -y ), side.At( V( x, StripTop ), -lip ), side.At( V( -x, StripTop ), -lip ) );
			var cap = new Wall( Vector3.Forward * (s * x), Vector3.Left * s, Vector3.Up );
			shell.Add( Kit.Frame, end.Select( p => cap.At( p ) ).ToArray() );
		}
		Bottom( shell, Rect( x, y, -y ) );
	}

	static void Jump( Shell shell, Vector3 size )
	{
		const int sides = 24;
		var deck = Plate( shell, size.x / 2, 7, 1.3f, PadTop, Kit.Marine );
		deck.Hole( Circle( Vector2.Zero, 25, sides, .5f ) );
		void Ring( float outer, float inner, Func<int, Color32> tint )
		{
			var a = Circle( Vector2.Zero, outer, sides, .5f );
			var b = Circle( Vector2.Zero, inner, sides, .5f );
			for ( int i = 0; i < sides; i++ )
			{
				int j = (i + 1) % sides;
				deck.Add( tint( i ), new[] { a[i], a[j], b[j], b[i] } );
			}
		}
		Ring( 25, 23.2f, _ => Kit.Steel );
		Ring( 23.2f, 21.6f, _ => Kit.Rubber );
		Ring( 21.6f, 15.8f, i => i % 6 == 5 ? Kit.Steel : Kit.Mint );
		Ring( 15.8f, 13.4f, _ => Kit.Rubber );
		Ring( 13.4f, 9.8f, _ => Kit.Mint );
		Ring( 9.8f, 6.8f, _ => Kit.Rubber );
		deck.Emit( shell, p => new Vector3( p.x, p.y, PadTop ) );
		var level = Level( 0 );
		Boss( shell, level, -PadTop, -PadTop - .7f, Kit.Steel, Kit.Lamp, Circle( Vector2.Zero, 6.8f, sides, .5f ) );
		foreach ( int x in new[] { -1, 1 } )
			foreach ( int y in new[] { -1, 1 } ) Bolt( shell, level, V( x * 22.5f, y * 22.5f ), 2.4f, -PadTop, -PadTop - .8f );
	}

	static void Launch( Shell shell, Vector3 size )
	{
		var deck = Plate( shell, size.x / 2, 5, 1.3f, PadTop, Kit.Marine );
		deck.Paint( Kit.Rubber, Sheet.Clipped( Rect( 26, 19.5f, -19.5f ), 2.5f ) );
		foreach ( float tip in new[] { -7f, 8, 23 } )
		{
			deck.Chevron( Facets.Shade( Kit.Lamp, -75 ), tip - 19, 1.6f, 11, 16.5f );
			deck.Chevron( Kit.Lamp, tip - 17.4f, 6.4f, 11, 16.5f );
		}
		foreach ( int s in new[] { -1, 1 } )
		{
			deck.Paint( Kit.Steel, Sheet.Clipped( new[] { V( -24, s * 24 - 2 ), V( 24, s * 24 - 2 ), V( 24, s * 24 + 2 ), V( -24, s * 24 + 2 ) }, 1.4f ) );
			deck.Rect( Kit.Frame, -20, s * 24 - 1, 6, s * 24 + 1 );
			deck.Rect( Kit.Lamp, 8, s * 24 - 1, 15, s * 24 + 1 );
			deck.Rect( Kit.Ivory, 17, s * 24 - 1, 21, s * 24 + 1 );
		}
		deck.Emit( shell, p => new Vector3( p.x, p.y, PadTop ) );
	}

	static void LaunchAnyWay( Shell shell, Vector3 size )
	{
		var deck = Plate( shell, size.x / 2, 5, 1.3f, PadTop, Kit.Marine );
		deck.Paint( Kit.Rubber, Sheet.Clipped( Rect( 25, 25, -25 ), 6 ) );
		deck.Paint( Kit.Steel, Circle( Vector2.Zero, 5.6f, 12, .5f ) );
		deck.Paint( Kit.Lamp, Circle( Vector2.Zero, 4, 12, .5f ) );
		foreach ( var way in compass ) ArrowOut( deck, Kit.Lamp, Vector2.Zero, way, 24, 7, 6.5f, 8.5f );
		deck.Emit( shell, p => new Vector3( p.x, p.y, PadTop ) );
	}

	/// <summary>A square-on target with a pyramid that points out of the wall.</summary>
	static void Rebound( Shell shell, Vector3 size )
	{
		const float top = 2.4f;
		var deck = Plate( shell, size.x / 2, 17, 1.8f, top, Kit.Marine );
		Vector2[] Diamond( float r ) => new[] { V( r, 0 ), V( 0, r ), V( -r, 0 ), V( 0, -r ) };
		deck.Paint( Kit.Rubber, Sheet.Clipped( Rect( 42, 42, -42 ), 13 ) );
		deck.Paint( Kit.Ivory, Diamond( 41 ) );
		deck.Paint( Kit.Rubber, Diamond( 32.5f ) );
		deck.Paint( Kit.Lamp, Diamond( 26 ) );
		deck.Paint( Kit.Rubber, Diamond( 17.5f ) );
		var foot = Diamond( 14 );
		var tip = Diamond( 5 );
		deck.Hole( foot );
		// Corner marks stay inside the rubber and point at the middle.
		for ( int i = 0; i < 4; i++ )
		{
			float a = MathF.PI / 4 + i * MathF.PI / 2;
			Vector2 out_ = V( MathF.Cos( a ), MathF.Sin( a ) ), side = V( -out_.y, out_.x );
			deck.Paint( Kit.Lamp, out_ * 36, out_ * 45 + side * 8, out_ * 45 - side * 8 );
		}
		deck.Emit( shell, p => new Vector3( p.x, p.y, top ) );
		var level = Level( 0 );
		for ( int i = 0; i < 4; i++ )
		{
			int j = (i + 1) % 4;
			shell.Add( Kit.Lamp, level.At( foot[i], -top ), level.At( foot[j], -top ), level.At( tip[j], -size.z ), level.At( tip[i], -size.z ) );
		}
		shell.Add( Kit.Ivory, tip.Select( p => level.At( p, -size.z ) ).ToArray() );
	}

	// ---- Previews ----

	/// <summary>The edges a player needs to see to judge a part's shape.</summary>
	public static List<(Vector3 A, Vector3 B)> Edges( PieceInfo info )
	{
		if ( info.Track != null ) return BankEdges( info.Track ).ToList();
		var lines = new List<(Vector3, Vector3)>();
		void Loop( params Vector3[] p )
		{
			for ( int i = 0; i < p.Length; i++ ) lines.Add( (p[i], p[(i + 1) % p.Length]) );
		}
		float x = info.Size.x / 2, y = info.Size.y / 2, z = info.Size.z;
		Loop( new( -x, -y, 0 ), new( x, -y, 0 ), new( x, y, 0 ), new( -x, y, 0 ) );
		if ( info.Prop )
		{
			// A floor mark with an arrow. The model itself shows the height.
			float w = MathF.Min( 9, y * .5f );
			lines.Add( (new( x + 3, -w, 0 ), new( x + 3 + w, 0, 0 )) );
			lines.Add( (new( x + 3, w, 0 ), new( x + 3 + w, 0, 0 )) );
			return lines;
		}
		if ( info.Kind == PieceKind.CornerRamp )
		{
			var peak = new Vector3( x, y, z );
			foreach ( var foot in new Vector3[] { new( -x, -y, 0 ), new( x, -y, 0 ), new( x, y, 0 ), new( -x, y, 0 ) } ) lines.Add( (foot, peak) );
			return lines;
		}
		if ( info.Curve is Curve curve )
		{
			var profile = Enumerable.Range( 0, curve.Segments + 1 ).Select( curve.Corner ).Append( new Vector2( x, z ) ).ToArray();
			foreach ( int s in new[] { -1, 1 } )
			{
				for ( int i = 1; i < profile.Length; i++ )
					lines.Add( (new( profile[i - 1].x, s * y, profile[i - 1].y ), new( profile[i].x, s * y, profile[i].y )) );
				lines.Add( (new( x, s * y, 0 ), new( x, s * y, z )) );
			}
			lines.Add( (new( profile[^2].x, -y, z ), new( profile[^2].x, y, z )) );
			lines.Add( (new( x, -y, z ), new( x, y, z )) );
			return lines;
		}
		if ( info.Rise > 0 )
		{
			lines.Add( (new( x, -y, z ), new( x, y, z )) );
			foreach ( int s in new[] { -1, 1 } )
			{
				lines.Add( (new( -x, s * y, 0 ), new( x, s * y, z )) );
				lines.Add( (new( x, s * y, 0 ), new( x, s * y, z )) );
			}
			return lines;
		}
		if ( info.Pad ) return lines.Select( l => (l.Item1.WithZ( z ), l.Item2.WithZ( z )) ).ToList();
		Loop( new( -x, -y, z ), new( x, -y, z ), new( x, y, z ), new( -x, y, z ) );
		foreach ( int s in new[] { -1, 1 } )
			foreach ( int t in new[] { -1, 1 } ) lines.Add( (new( s * x, t * y, 0 ), new( s * x, t * y, z )) );
		return lines;
	}

	/// <summary>White line work for previews and selection. With paint it also carries the arrows and stripes,
	/// lifted a hair off the surface, so direction stays readable on a plain glass ghost.</summary>
	public static Facets Lines( PieceInfo info, bool paint )
	{
		var white = new Color32( 255, 255, 255, 255 );
		var skin = new Facets();
		float thick = info.Zone ? 5 : info.Pad || info.Prop ? .6f : info.Size.x > 120 ? 1.6f : .8f;
		foreach ( var (a, b) in Edges( info ) )
		{
			var way = b - a;
			if ( way.Length < .1f ) continue;
			var pose = new Transform( (a + b) / 2, Rotation.LookAt( way.Normal, MathF.Abs( way.Normal.z ) > .9f ? Vector3.Forward : Vector3.Up ) );
			skin.Box( pose, new Vector3( way.Length / 2 + thick, thick, thick ), white, white );
		}
		for ( int i = 0; i < skin.Vertices.Count; i++ ) skin.Vertices[i] = skin.Vertices[i] with { Color = white };
		if ( !paint || info.Prop ) return skin;
		foreach ( var (a, b, c, n, tint) in Triangles( Make( info ) ) )
			if ( Same( tint, Kit.Ivory ) || Same( tint, Kit.Lamp ) || Same( tint, Kit.Mint ) )
				skin.Face( a + n * .3f, b + n * .3f, c + n * .3f, white );
		return skin;
	}

	static bool Same( Color32 a, Color32 b ) => a.r == b.r && a.g == b.g && a.b == b.b;

	public static IEnumerable<(Vector3 A, Vector3 B, Vector3 C, Vector3 N, Color32 Tint)> Triangles( Facets skin )
	{
		var v = skin.Vertices;
		for ( int i = 0; i + 2 < v.Count; i += 3 ) yield return (v[i].Position, v[i + 1].Position, v[i + 2].Position, v[i].Normal, v[i].Color);
	}
}
