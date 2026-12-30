namespace Overshoot;

/// <summary>Every part's drawn shape, in local inches. Riding faces lie exactly on the collision hulls and all paint on
/// them is coplanar. Side detail is recessed, so parts that touch never fight over a surface.</summary>
public static class PieceShapes
{
	static readonly Color32 Teal = new( 55, 170, 147, 255 );
	static readonly Color32 MarineHigh = Facets.Shade( Kit.Marine, 15 );
	static Vector2 V( float x, float y ) => new( x, y );

	/// <summary>The jump, launch and strip tops sit low so that feet and tyres do not sink into them.</summary>
	public const float StripTop = 2, PadTop = 2.8f;

	public static Facets Make( PieceKind kind )
	{
		var shell = new Shell();
		var size = PieceInfo.Of( kind ).Size;
		switch ( kind )
		{
			case PieceKind.Block:
			case PieceKind.HalfBlock: Block( shell, size ); break;
			case PieceKind.Deck: Deck( shell, size ); break;
			case PieceKind.Wedge:
			case PieceKind.LongRamp: Ramp( shell, size ); break;
			case PieceKind.SmallBank:
			case PieceKind.SurfBank: Bank( shell, size ); break;
			case PieceKind.BankedTurn: Turn( shell ); break;
			case PieceKind.BoostStrip: Strip( shell, size ); break;
			case PieceKind.JumpPad: Jump( shell, size ); break;
			case PieceKind.LaunchPad: Launch( shell, size ); break;
			case PieceKind.Rebound: Rebound( shell, size ); break;
			default: Crate( shell, size ); break;
		}
		return shell.Finish();
	}

	// ---- Shared construction ----

	/// <summary>How the recessed steelwork on a side is laid out.</summary>
	struct Works
	{
		public float BayU, BayV, Margin, Top, Depth, Bolt;
		public bool Brace, Badge;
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
			int across = Math.Max( 1, (int)MathF.Round( (right - left) / works.BayU ) ), rows = Math.Max( 1, (int)MathF.Round( (high - low) / works.BayV ) );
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
					Recess( shell, wall, bay, hole, bed, works, (i + j) % 2 == 0, works.Badge && j == 0 && (across < 3 || i == across / 2 || i == (across - 1) / 2) );
				}
		}
		sheet.Emit( shell, p => wall.At( p ) );
	}

	static void Recess( Shell shell, Wall wall, Vector2[] bay, Vector2[] hole, Vector2[] bed, Works works, bool even, bool badge )
	{
		for ( int i = 0; i < hole.Length; i++ )
		{
			int j = (i + 1) % hole.Length;
			var way = (hole[j] - hole[i]).Normal;
			// The sill catches the light. The other lips read as a dark seam.
			shell.Add( way.x > .5f ? Kit.Plate : Kit.Gap, wall.At( hole[i] ), wall.At( hole[j] ), wall.At( bed[j], works.Depth ), wall.At( bed[i], works.Depth ) );
		}
		shell.Add( Kit.Marine, bed.Select( p => wall.At( p, works.Depth ) ).ToArray() );
		float width = bed.Max( p => p.x ) - bed.Min( p => p.x ), height = bed.Max( p => p.y ) - bed.Min( p => p.y );
		var middle = Vector2.Zero;
		foreach ( var p in bed ) middle += p / bed.Length;
		if ( works.Brace && bay.Length == 4 && height > 10 )
		{
			float reach = height / 2 - .4f, lean = MathF.Min( reach * .55f, width * .3f ) * (even ? 1 : -1), half = MathF.Min( 6, width * .09f );
			Boss( shell, wall, works.Depth, works.Depth * .5f, Kit.Frame, Kit.Plate,
				middle + V( -lean - half, -reach ), middle + V( -lean + half, -reach ), middle + V( lean + half, reach ), middle + V( lean - half, reach ) );
		}
		if ( badge && width > 24 && height > 9 ) Badge( shell, wall, middle, MathF.Min( MathF.Min( width / 38, height / 13 ), 2.4f ), works.Depth );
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

	/// <summary>The kit's plaque: three slanted bars, amber either side of ivory.</summary>
	static void Badge( Shell shell, Wall wall, Vector2 at, float scale, float depth )
	{
		var ring = Sheet.Clipped( new[] { at + V( -10, -4 ) * scale, at + V( 10, -4 ) * scale, at + V( 10, 4 ) * scale, at + V( -10, 4 ) * scale }, scale );
		var face = new Sheet( Kit.Rubber, ring );
		for ( int i = -1; i <= 1; i++ )
		{
			float x = i * 5;
			face.Paint( i == 0 ? Kit.Ivory : Kit.Amber, at + V( x - 2.6f, -2.6f ) * scale, at + V( x + .6f, -2.6f ) * scale, at + V( x + 2.6f, 2.6f ) * scale, at + V( x - .6f, 2.6f ) * scale );
		}
		float to = depth * .25f;
		for ( int i = 0; i < ring.Length; i++ )
		{
			int j = (i + 1) % ring.Length;
			shell.Add( Kit.Gap, wall.At( ring[i], depth ), wall.At( ring[j], depth ), wall.At( ring[j], to ), wall.At( ring[i], to ) );
		}
		face.Emit( shell, p => wall.At( p, to ) );
	}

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
		Box( shell, size, new Works { BayU = 50, BayV = 50, Margin = 5, Top = 5, Depth = 2, Bolt = 1.3f, Brace = true, Badge = true } );
		var deck = new Sheet( Kit.Plate, Rect( 25, 25, -25 ) );
		foreach ( int x in new[] { -13, -4, 5, 14 } ) deck.Rect( Kit.Frame, x - 1, -18, x, 18 );
		foreach ( int s in new[] { -1, 1 } )
		{
			deck.Rect( Kit.Gap, s * 21, -18, s * 22, 18 );
			deck.Rect( Kit.Steel, s * 22, -18, s * 25, 18 );
		}
		Rails( deck, 25, 18, 19, 22, Kit.Marine );
		deck.Emit( shell, p => new Vector3( p.x, p.y, size.z ) );
	}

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

	static void Deck( Shell shell, Vector3 size )
	{
		Box( shell, size, new Works { BayU = 50, BayV = 50, Margin = 5, Top = 5, Depth = 2, Bolt = 1.2f, Badge = true } );
		var deck = new Sheet( Kit.Steel, Rect( 100, 100, -100 ) );
		deck.Rect( Kit.Gap, -95, -95, 95, 95 );
		deck.Rect( Kit.Marine, -93, -93, 93, 93 );
		deck.Rect( Kit.Gap, -84, -84, 84, 84 );
		var pale = Facets.Shade( Kit.Plate, 6 );
		for ( int i = 0; i < 4; i++ )
			for ( int j = 0; j < 4; j++ )
			{
				float x = -82 + i * 41.25f, y = -82 + j * 41.25f;
				deck.Rect( (i + j) % 2 == 0 ? Kit.Plate : pale, x, y, x + 40.25f, y + 40.25f );
			}
		foreach ( int x in new[] { -1, 1 } )
			foreach ( int y in new[] { -1, 1 } )
			{
				deck.Rect( Kit.Ivory, x * 74, y * 74, x * 56, y * 70 );
				deck.Rect( Kit.Ivory, x * 74, y * 74, x * 70, y * 56 );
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
		var web = new Works { BayU = 500, BayV = 500, Margin = wide ? 6 : 4, Top = wide ? 7 : 4.5f, Depth = 2, Bolt = wide ? 1.6f : 0, Badge = wide };
		var back = new Works { BayU = 50, BayV = 500, Margin = 5, Top = 5, Depth = 2, Bolt = 1.3f, Brace = true, Badge = !wide };
		Underside( shell, size, web, back );

		var deck = new Sheet( Kit.Frame, Rect( x, y, -y ) );
		float toe = wide ? 4 : 3, seam = wide ? 2 : 1, lane = wide ? 40 : 18;
		deck.Rect( Kit.Steel, -x, -y, -x + toe, y );
		deck.Rect( Kit.Gap, -x + toe, -y, -x + toe + seam, y );
		foreach ( int p in wide ? new[] { -56, -24, 8, 40 } : new[] { -15, 1 } )
		{
			float paint = wide ? 7 : 4, tip = wide ? 16 : 8;
			deck.Chevron( Kit.Gap, p + paint, wide ? 3 : 2, tip, lane );
			deck.Chevron( Kit.Ivory, p, paint, tip, lane );
		}
		deck.Rect( Kit.Gap, x - toe - seam, -y, x - toe, y );
		deck.Rect( Kit.Steel, x - toe, -y, x, y );
		if ( wide ) Rails( deck, x, 40, 42, 47, Kit.Amber );
		else Rails( deck, x, 18, 19, 22, Kit.Amber );
		float slope = size.z / size.x;
		deck.Emit( shell, p => new Vector3( p.x, p.y, (p.x + x) * slope ) );
	}

	static void Bank( Shell shell, Vector3 size )
	{
		bool big = size.x > 150;
		float x = size.x / 2, y = size.y / 2, k = big ? 2 : 1;
		var web = new Works { BayU = big ? 100 : 500, BayV = big ? 125 : 500, Margin = big ? 9 : 6, Top = big ? 13 : 8, Depth = big ? 3 : 2, Bolt = big ? 2.4f : 1.8f, Badge = true };
		var back = new Works { BayU = 50 * k, BayV = 125, Margin = big ? 8 : 5, Top = big ? 8 : 5, Depth = big ? 3 : 2, Bolt = big ? 2.4f : 1.4f, Brace = true, Badge = big };
		Underside( shell, size, web, back );

		// Painted with U along the ride and V up the slope.
		var deck = new Sheet( Kit.Marine, Rect( y, x, -x ) );
		deck.Rect( MarineHigh, -y, 0, y, x );
		float lane = big ? 81 : 40, paint = big ? 13 : 7, shadow = big ? 5 : 3, tip = big ? 28 : 16;
		foreach ( int s in new[] { -1, 1 } )
			foreach ( float p in big ? new float[] { 14, 58, 102, 146 } : new float[] { 12, 40, 68 } )
			{
				deck.Chevron( Kit.Gap, s * (p + paint), s * shadow, s * tip, lane );
				deck.Chevron( Kit.Ivory, s * p, s * paint, s * tip, lane );
			}
		foreach ( int s in new[] { -1, 1 } )
		{
			deck.Rect( Kit.Gap, s * (y - 3 * k), -x, s * (y - 2 * k), x );
			deck.Rect( Kit.Steel, s * (y - 2 * k), -x, s * y, x );
		}
		if ( big ) Rails( deck, y, 81, 84, 93, Kit.Amber );
		else Rails( deck, y, 40, 42, 47, Kit.Amber );
		float slope = size.z / size.x;
		// U grows to the left while V grows forward, so the map mirrors U to keep the paint facing up.
		deck.Emit( shell, p => new Vector3( p.y, -p.x, (p.y + x) * slope ) );
	}

	static void Turn( Shell shell )
	{
		const int arc = BankedTurn.Arc;
		// Painted from above and dropped onto the collision triangles, so stripes stay straight and true.
		var deck = new Sheet();
		var planes = new List<(Vector3 P, Vector3 N)>();
		static Vector2 Flat( Vector3 p ) => V( p.x, p.y );
		foreach ( var (a, b, c) in BankedTurn.Faces() )
		{
			deck.Add( Kit.Marine, new[] { Flat( a ), Flat( b ), Flat( c ) }, planes.Count );
			// One triangle at the exit lies flat on the floor and has no hull. Lift the paint a hair so it cannot flicker there.
			bool level = MathF.Max( a.z, MathF.Max( b.z, c.z ) ) < .01f;
			planes.Add( (level ? a + Vector3.Up * .04f : a, Vector3.Cross( b - a, c - a ).Normal) );
		}
		static Vector2 Polar( float r, float degrees ) =>
			V( -200 + r * MathF.Sin( degrees * MathF.PI / 180 ), 200 - r * MathF.Cos( degrees * MathF.PI / 180 ) );
		void Band( Color32 tint, float inner, float outer )
		{
			const float step = 90f / arc;
			for ( int i = 0; i < arc; i++ )
				deck.Paint( tint, Polar( inner, i * step ), Polar( outer, i * step ), Polar( outer, (i + 1) * step ), Polar( inner, (i + 1) * step ) );
		}
		void Arrow( Color32 tint, float start, float wide )
		{
			// The point leads along the turn at the middle of the bank.
			const float tip = 7.4f, middle = 243;
			foreach ( float r in new[] { 118f, 368 } )
				deck.Paint( tint, Polar( r, start ), Polar( middle, start + tip ), Polar( middle, start + tip + wide ), Polar( r, start + wide ) );
		}
		Band( MarineHigh, 250, 400 );
		for ( int i = 0; i < 7; i++ )
		{
			float start = .5f + i * 90f / 7;
			Arrow( Kit.Gap, start + 3.3f, 1.2f );
			Arrow( Kit.Ivory, start, 3.3f );
		}
		Band( Kit.Gap, 117, 121 );
		Band( Kit.Amber, 107, 117 );
		Band( Kit.Steel, 99, 107 );
		Band( Kit.Gap, 362, 367 );
		Band( Kit.Amber, 367, 381 );
		Band( Kit.Steel, 381, 401 );
		deck.Emit( shell, ( f, p ) =>
		{
			var (o, n) = planes[f];
			return new Vector3( p.x, p.y, o.z - (n.x * (p.x - o.x) + n.y * (p.y - o.y)) / n.z );
		} );

		for ( int i = 0; i < arc; i++ )
		{
			var a = BankedTurn.Point( i / (float)arc, 1 );
			var b = BankedTurn.Point( (i + 1) / (float)arc, 1 );
			var c = BankedTurn.Point( i / (float)arc, 0 );
			var d = BankedTurn.Point( (i + 1) / (float)arc, 0 );
			float length = (b - a).WithZ( 0 ).Length;
			var outline = new List<Vector2> { V( 0, 0 ), V( length, 0 ) };
			if ( b.z > .01f ) outline.Add( V( length, b.z ) );
			if ( a.z > .01f ) outline.Add( V( 0, a.z ) );
			Side( shell, new Wall( a.WithZ( 0 ), (b - a).WithZ( 0 ), Vector3.Up ), outline.ToArray(),
				new Works { BayU = 500, BayV = 500, Margin = 6, Top = 16, Depth = 3, Bolt = 2, Brace = true, Badge = i % 4 == 1 || i % 4 == 2 } );
			shell.Add( Kit.Frame, c.WithZ( 0 ), d.WithZ( 0 ), b.WithZ( 0 ), a.WithZ( 0 ) );
		}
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

	/// <summary>Three whole arrows per tile with matching ends, so a row reads as one painted track.</summary>
	static void Strip( Shell shell, Vector3 size )
	{
		float x = size.x / 2, y = size.y / 2, lip = y - 1.4f;
		var deck = new Sheet( Kit.Rubber, Rect( x, lip, -lip ) );
		for ( int i = 0; i < 3; i++ )
		{
			float p = -x + 3.2f + i * 100 / 3f;
			deck.Chevron( Teal, p, 2, 14, 18 );
			deck.Chevron( Kit.Mint, p + 2, 10.5f, 14, 18 );
		}
		foreach ( int s in new[] { -1, 1 } )
		{
			deck.Rect( Kit.Frame, -x, s * 18, x, s * 19.4f );
			deck.Rect( Kit.Steel, -x, s * 19.4f, x, s * 21 );
			deck.Rect( Kit.Marine, -x, s * 21, x, s * lip );
			for ( int i = 0; i < 3; i++ )
			{
				float p = -x + 5 + i * 100 / 3f;
				void Dash( float from, float to, Color32 tint ) =>
					deck.Paint( tint, V( p + from, s * 26.6f ), V( p + to, s * 26.6f ), V( p + to + 2.5f, s * 23 ), V( p + from + 2.5f, s * 23 ) );
				Dash( 0, 3, Teal );
				Dash( 5, 9, Teal );
				Dash( 11, 22, Kit.Mint );
			}
		}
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

	/// <summary>Stand-in for the two imported models. Only offline tools look at it.</summary>
	static void Crate( Shell shell, Vector3 size )
	{
		Box( shell, size, new Works { BayU = 500, BayV = 500, Margin = 3, Top = 3, Depth = 1 } );
		shell.Add( Kit.Marine, Rect( size.x / 2, size.y / 2, -size.y / 2 ).Select( p => new Vector3( p.x, p.y, size.z ) ).ToArray() );
	}

	// ---- Previews ----

	/// <summary>The edges a player needs to see to judge a part's shape.</summary>
	public static List<(Vector3 A, Vector3 B)> Edges( PieceKind kind )
	{
		var info = PieceInfo.Of( kind );
		var lines = new List<(Vector3, Vector3)>();
		void Loop( params Vector3[] p )
		{
			for ( int i = 0; i < p.Length; i++ ) lines.Add( (p[i], p[(i + 1) % p.Length]) );
		}
		float x = info.Size.x / 2, y = info.Size.y / 2, z = info.Size.z;
		if ( kind == PieceKind.BankedTurn )
		{
			const int n = BankedTurn.Arc;
			for ( int i = 0; i < n; i++ )
			{
				Vector3 a = BankedTurn.Point( i / (float)n, 1 ), b = BankedTurn.Point( (i + 1) / (float)n, 1 );
				lines.Add( (a, b) );
				if ( a.z + b.z > 1 ) lines.Add( (a.WithZ( 0 ), b.WithZ( 0 )) );
				lines.Add( (BankedTurn.Point( i / (float)n, 0 ), BankedTurn.Point( (i + 1) / (float)n, 0 )) );
			}
			lines.Add( (BankedTurn.Point( 0, 0 ), BankedTurn.Point( 0, 1 )) );
			lines.Add( (BankedTurn.Point( 1, 0 ), BankedTurn.Point( 1, 1 )) );
			var top = BankedTurn.Point( .5f, 1 );
			lines.Add( (top.WithZ( 0 ), top) );
			return lines;
		}
		Loop( new( -x, -y, 0 ), new( x, -y, 0 ), new( x, y, 0 ), new( -x, y, 0 ) );
		if ( info.Prop )
		{
			// A floor mark with an arrow. The model itself shows the height.
			float w = MathF.Min( 9, y * .5f );
			lines.Add( (new( x + 3, -w, 0 ), new( x + 3 + w, 0, 0 )) );
			lines.Add( (new( x + 3, w, 0 ), new( x + 3 + w, 0, 0 )) );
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
	public static Facets Lines( PieceKind kind, bool paint )
	{
		var info = PieceInfo.Of( kind );
		var white = new Color32( 255, 255, 255, 255 );
		var skin = new Facets();
		float thick = info.Pad || info.Prop ? .6f : info.Size.x > 120 ? 1.6f : .8f;
		foreach ( var (a, b) in Edges( kind ) )
		{
			var way = b - a;
			if ( way.Length < .1f ) continue;
			var pose = new Transform( (a + b) / 2, Rotation.LookAt( way.Normal, MathF.Abs( way.Normal.z ) > .9f ? Vector3.Forward : Vector3.Up ) );
			skin.Box( pose, new Vector3( way.Length / 2 + thick, thick, thick ), white, white );
		}
		for ( int i = 0; i < skin.Vertices.Count; i++ ) skin.Vertices[i] = skin.Vertices[i] with { Color = white };
		if ( !paint || info.Prop ) return skin;
		foreach ( var (a, b, c, n, tint) in Triangles( Make( kind ) ) )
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
