namespace Overshoot;

static class PadShapes
{
	// The tops sit low so that feet do not sink into them.
	const float BoostStripTop = 2, PadTop = 2.8f, ReboundTop = 2.4f;
	const int DiscSides = 24;
	const int ArrowsPerStrip = 3;
	static readonly Color32 Teal = new( 55, 170, 147, 255 );

	static Sheet AddBevelledPlate( Shell shell, float half, float cornerCut, float bevel, float top )
	{
		var outer = ConvexPolygon.WithCutCorners( ConvexPolygon.CentredRectangle( half, half ), cornerCut );
		var inner = ConvexPolygon.Shrunk( outer, bevel );
		var floor = Wall.Floor;
		float shoulder = top * .5f;
		for ( int i = 0; i < outer.Length; i++ )
		{
			int next = (i + 1) % outer.Length;
			shell.Add( Kit.Frame, floor.At( outer[i] ), floor.At( outer[next] ), floor.Raised( outer[next], shoulder ), floor.Raised( outer[i], shoulder ) );
			shell.Add( Kit.Steel, floor.Raised( outer[i], shoulder ), floor.Raised( outer[next], shoulder ), floor.Raised( inner[next], top ), floor.Raised( inner[i], top ) );
		}
		Steelwork.AddBottom( shell, outer );
		return new Sheet( Kit.Marine, inner );
	}

	public static void AddBoostStrip( Shell shell, Vector3 size )
	{
		const float bevel = 1.4f, shoulder = 1;
		float x = size.x / 2, y = size.y / 2, lip = y - bevel;
		var deck = new Sheet( Kit.Rubber, ConvexPolygon.CentredRectangle( x, lip ) );
		for ( int i = 0; i < ArrowsPerStrip; i++ )
		{
			float start = -x + 3.2f + i * size.x / ArrowsPerStrip;
			deck.PaintChevron( Teal, start, 2, 14, 18 );
			deck.PaintChevron( Kit.Mint, start + 2, 10.5f, 14, 18 );
		}
		foreach ( int side in Symmetry.BothSides ) PaintStripBorder( deck, side, size.x, lip );
		deck.EmitLevel( shell, BoostStripTop );

		var endOutline = new Vector2[] { new( -y, 0 ), new( y, 0 ), new( y, shoulder ), new( lip, BoostStripTop ), new( -lip, BoostStripTop ), new( -y, shoulder ) };
		void AddLongSideAndEnd( Wall longSide, Wall end )
		{
			shell.Add( Kit.Frame, ConvexPolygon.StandingRectangle( x, shoulder ).Select( longSide.At ).ToArray() );
			shell.Add( Kit.Steel, longSide.At( new( -x, shoulder ) ), longSide.At( new( x, shoulder ) ),
				longSide.Sunk( new( x, BoostStripTop ), y - lip ), longSide.Sunk( new( -x, BoostStripTop ), y - lip ) );
			shell.Add( Kit.Frame, endOutline.Select( end.At ).ToArray() );
		}
		AddLongSideAndEnd( Wall.FacingLeft( y ), Wall.FacingBackward( x ) );
		AddLongSideAndEnd( Wall.FacingRight( y ), Wall.FacingForward( x ) );
		Steelwork.AddBottom( shell, ConvexPolygon.CentredRectangle( x, y ) );
	}

	static void PaintStripBorder( Sheet deck, int side, float length, float lip )
	{
		float x = length / 2;
		deck.PaintRectangle( Kit.Frame, -x, side * 18, x, side * 19.4f );
		deck.PaintRectangle( Kit.Steel, -x, side * 19.4f, x, side * 21 );
		deck.PaintRectangle( Kit.Marine, -x, side * 21, x, side * lip );
		for ( int i = 0; i < ArrowsPerStrip; i++ )
		{
			float start = -x + 5 + i * length / ArrowsPerStrip;
			void PaintSlantedDash( float from, float to, Color32 tint ) =>
				deck.Paint( tint, new( start + from, side * 26.6f ), new( start + to, side * 26.6f ),
					new( start + to + 2.5f, side * 23 ), new( start + from + 2.5f, side * 23 ) );
			PaintSlantedDash( 0, 3, Teal );
			PaintSlantedDash( 5, 9, Teal );
			PaintSlantedDash( 11, 22, Kit.Mint );
		}
	}

	public static void AddJumpPad( Shell shell, Vector3 size )
	{
		var deck = AddBevelledPlate( shell, size.x / 2, 7, 1.3f, PadTop );
		deck.CutHole( Disc( 25 ) );
		AddRing( deck, 25, 23.2f, _ => Kit.Steel );
		AddRing( deck, 23.2f, 21.6f, _ => Kit.Rubber );
		AddRing( deck, 21.6f, 15.8f, i => i % 6 == 5 ? Kit.Steel : Kit.Mint );
		AddRing( deck, 15.8f, 13.4f, _ => Kit.Rubber );
		AddRing( deck, 13.4f, 9.8f, _ => Kit.Mint );
		AddRing( deck, 9.8f, 6.8f, _ => Kit.Rubber );
		deck.EmitLevel( shell, PadTop );
		Steelwork.AddRaisedPlate( shell, Wall.Floor, Disc( 6.8f ), -PadTop, -PadTop - .7f, Kit.Steel, Kit.Lamp );
		foreach ( var (x, y) in Symmetry.FourCorners )
			Steelwork.AddBolt( shell, Wall.Floor, new( x * 22.5f, y * 22.5f ), 2.4f, -PadTop, -PadTop - .8f );
	}

	static Vector2[] Disc( float radius ) => ConvexPolygon.Regular( Vector2.Zero, radius, DiscSides, .5f );

	static void AddRing( Sheet deck, float outerRadius, float innerRadius, Func<int, Color32> tintOfSegment )
	{
		var outer = Disc( outerRadius );
		var inner = Disc( innerRadius );
		for ( int i = 0; i < DiscSides; i++ )
		{
			int next = (i + 1) % DiscSides;
			deck.AddMaterial( tintOfSegment( i ), new[] { outer[i], outer[next], inner[next], inner[i] } );
		}
	}

	public static void AddLaunchPad( Shell shell, Vector3 size )
	{
		var deck = AddBevelledPlate( shell, size.x / 2, 5, 1.3f, PadTop );
		deck.Paint( Kit.Rubber, ConvexPolygon.WithCutCorners( ConvexPolygon.CentredRectangle( 26, 19.5f ), 2.5f ) );
		var dimLamp = Facets.Shade( Kit.Lamp, -75 );
		foreach ( float tip in new[] { -7f, 8, 23 } )
		{
			deck.PaintChevron( dimLamp, tip - 19, 1.6f, 11, 16.5f );
			deck.PaintChevron( Kit.Lamp, tip - 17.4f, 6.4f, 11, 16.5f );
		}
		foreach ( int side in Symmetry.BothSides )
		{
			float y = side * 24;
			deck.Paint( Kit.Steel, ConvexPolygon.WithCutCorners( ConvexPolygon.Rectangle( -24, y - 2, 24, y + 2 ), 1.4f ) );
			deck.PaintRectangle( Kit.Frame, -20, y - 1, 6, y + 1 );
			deck.PaintRectangle( Kit.Lamp, 8, y - 1, 15, y + 1 );
			deck.PaintRectangle( Kit.Ivory, 17, y - 1, 21, y + 1 );
		}
		deck.EmitLevel( shell, PadTop );
	}

	public static void AddReboundPlate( Shell shell, Vector3 size )
	{
		var deck = AddBevelledPlate( shell, size.x / 2, 17, 1.8f, ReboundTop );
		deck.Paint( Kit.Rubber, ConvexPolygon.WithCutCorners( ConvexPolygon.CentredRectangle( 42, 42 ), 13 ) );
		deck.Paint( Kit.Ivory, Diamond( 41 ) );
		deck.Paint( Kit.Rubber, Diamond( 32.5f ) );
		deck.Paint( Kit.Lamp, Diamond( 26 ) );
		deck.Paint( Kit.Rubber, Diamond( 17.5f ) );
		Vector2[] pyramidFoot = Diamond( 14 ), pyramidTip = Diamond( 5 );
		deck.CutHole( pyramidFoot );
		for ( int i = 0; i < 4; i++ ) PaintInwardCornerMark( deck, MathF.PI / 4 + i * MathF.PI / 2 );
		deck.EmitLevel( shell, ReboundTop );

		var floor = Wall.Floor;
		for ( int i = 0; i < 4; i++ )
		{
			int next = (i + 1) % 4;
			shell.Add( Kit.Lamp, floor.Raised( pyramidFoot[i], ReboundTop ), floor.Raised( pyramidFoot[next], ReboundTop ),
				floor.Raised( pyramidTip[next], size.z ), floor.Raised( pyramidTip[i], size.z ) );
		}
		shell.Add( Kit.Ivory, pyramidTip.Select( p => floor.Raised( p, size.z ) ).ToArray() );
	}

	static Vector2[] Diamond( float radius ) => new Vector2[] { new( radius, 0 ), new( 0, radius ), new( -radius, 0 ), new( 0, -radius ) };

	static void PaintInwardCornerMark( Sheet deck, float angle )
	{
		var outward = new Vector2( MathF.Cos( angle ), MathF.Sin( angle ) );
		var sideways = new Vector2( -outward.y, outward.x );
		deck.Paint( Kit.Lamp, outward * 36, outward * 45 + sideways * 8, outward * 45 - sideways * 8 );
	}
}
