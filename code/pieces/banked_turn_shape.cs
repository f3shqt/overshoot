namespace Overshoot;

static class BankedTurnShape
{
	const float CentreX = -200, CentreY = 200;
	const float LevelHeight = .01f, LevelPaintLift = .04f;
	const float DegreesPerSegment = 90f / BankedTurn.Arc;
	const int ArrowCount = 7;
	const float ArrowTipDegrees = 7.4f, ArrowPaintDegrees = 3.3f, ArrowShadowDegrees = 1.2f, ArrowTipRadius = 243;
	static readonly float[] ArrowArmRadii = { 118, 368 };
	static readonly BayLayout OuterWall = new()
	{
		BayWidth = BayLayout.WholeSide, BayHeight = BayLayout.WholeSide, FrameWidth = 6, TopRailWidth = 16, Depth = 3, BoltRadius = 2
	};

	readonly record struct Slope( Vector3 Point, Vector3 Normal )
	{
		public Vector3 PointAbove( Vector2 point ) => new( point.x, point.y,
			Point.z - (Normal.x * (point.x - Point.x) + Normal.y * (point.y - Point.y)) / Normal.z );
	}

	public static void Add( Shell shell )
	{
		AddRidingFace( shell );
		for ( int segment = 0; segment < BankedTurn.Arc; segment++ )
			AddOuterWallAndBottom( shell, segment / (float)BankedTurn.Arc, (segment + 1) / (float)BankedTurn.Arc );
	}

	// Painted from above and dropped onto the collision triangles, so stripes stay straight.
	static void AddRidingFace( Shell shell )
	{
		var deck = new Sheet();
		var slopes = new List<Slope>();
		foreach ( var (a, b, c) in BankedTurn.Faces() )
		{
			deck.AddMaterial( Kit.Marine, new[] { FromAbove( a ), FromAbove( b ), FromAbove( c ) }, slopes.Count );
			slopes.Add( new( IsLevel( a, b, c ) ? a + Vector3.Up * LevelPaintLift : a, Vector3.Cross( b - a, c - a ).Normal ) );
		}
		PaintBand( deck, SlopeShapes.UpperBankTint, 250, 400 );
		for ( int i = 0; i < ArrowCount; i++ )
		{
			float start = .5f + i * 90f / ArrowCount;
			PaintArrow( deck, Kit.Gap, start + ArrowPaintDegrees, ArrowShadowDegrees );
			PaintArrow( deck, Kit.Ivory, start, ArrowPaintDegrees );
		}
		PaintBand( deck, Kit.Gap, 117, 121 );
		PaintBand( deck, Kit.Amber, 107, 117 );
		PaintBand( deck, Kit.Steel, 99, 107 );
		PaintBand( deck, Kit.Gap, 362, 367 );
		PaintBand( deck, Kit.Amber, 367, 381 );
		PaintBand( deck, Kit.Steel, 381, 401 );
		deck.Emit( shell, ( slope, point ) => slopes[slope].PointAbove( point ) );
	}

	static Vector2 FromAbove( Vector3 point ) => new( point.x, point.y );

	// Such a triangle has no hull and would flicker against the floor.
	static bool IsLevel( Vector3 a, Vector3 b, Vector3 c ) => MathF.Max( a.z, MathF.Max( b.z, c.z ) ) < LevelHeight;

	static void PaintBand( Sheet deck, Color32 tint, float innerRadius, float outerRadius )
	{
		for ( int i = 0; i < BankedTurn.Arc; i++ )
		{
			float start = i * DegreesPerSegment, end = (i + 1) * DegreesPerSegment;
			deck.Paint( tint, OnArc( innerRadius, start ), OnArc( outerRadius, start ), OnArc( outerRadius, end ), OnArc( innerRadius, end ) );
		}
	}

	static void PaintArrow( Sheet deck, Color32 tint, float startDegrees, float widthDegrees )
	{
		float tipDegrees = startDegrees + ArrowTipDegrees;
		foreach ( float armRadius in ArrowArmRadii )
			deck.Paint( tint, OnArc( armRadius, startDegrees ), OnArc( ArrowTipRadius, tipDegrees ),
				OnArc( ArrowTipRadius, tipDegrees + widthDegrees ), OnArc( armRadius, startDegrees + widthDegrees ) );
	}

	static Vector2 OnArc( float radius, float degrees ) => new(
		CentreX + radius * MathF.Sin( degrees * MathF.PI / 180 ),
		CentreY - radius * MathF.Cos( degrees * MathF.PI / 180 ) );

	static void AddOuterWallAndBottom( Shell shell, float start, float end )
	{
		Vector3 outerStart = BankedTurn.Point( start, 1 ), outerEnd = BankedTurn.Point( end, 1 );
		Vector3 innerStart = BankedTurn.Point( start, 0 ), innerEnd = BankedTurn.Point( end, 0 );
		var along = (outerEnd - outerStart).WithZ( 0 );
		var outline = new List<Vector2> { new( 0, 0 ), new( along.Length, 0 ) };
		if ( outerEnd.z > LevelHeight ) outline.Add( new( along.Length, outerEnd.z ) );
		if ( outerStart.z > LevelHeight ) outline.Add( new( 0, outerStart.z ) );
		Steelwork.AddSide( shell, new Wall( outerStart.WithZ( 0 ), along, Vector3.Up ), outline.ToArray(), OuterWall );
		shell.Add( Kit.Frame, innerStart.WithZ( 0 ), innerEnd.WithZ( 0 ), outerEnd.WithZ( 0 ), outerStart.WithZ( 0 ) );
	}
}
