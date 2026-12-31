namespace Overshoot;

/// <summary>Arrows, squares and rings round the middle of what is selected.</summary>
internal readonly partial struct HandleView
{
	const float ArrowStartPixels = 20, ArrowPixels = 118, ArrowHeadPixels = 20, ArrowReachPixels = 13;
	const float SquareAwayPixels = 52, SquarePixels = 18, SquareReachPixels = 14;
	const float MiddlePixels = 13, RingPixels = 118, OuterRingPixels = 146;
	/// <summary>How much a square has to face the eye to be of use.</summary>
	const float LeastFacing = .2f;
	/// <summary>A ring that faces the eye less than this looks like a line, and the mouse cannot go round it.</summary>
	const float EdgeOn = .3f;

	static Color TintOf( int axis ) => axis switch { 0 => lengthTint, 1 => widthTint, _ => heightTint };

	Vector3 TowardEye( Vector3 from ) => (camera.WorldPosition - from).Normal;
	float UnitsFor( float pixels, Vector3 at ) => pixels * Scale * UnitsPerPixel( at );

	/// <summary>Level arrows point to the viewer's side. Pointing away, they would lie over the upright one.</summary>
	Vector3 WayOf( int axis, Vector3 middle )
	{
		const float SeenFromTheSide = .1f;
		var along = Side.Along( axis );
		return axis != Side.Upright && Vector3.Dot( along, TowardEye( middle ) ) < -SeenFromTheSide ? -along : along;
	}

	// ---- moving

	(Vector2 Foot, Vector2 Knob)? ArrowOf( MoveHandle handle, Vector3 middle )
	{
		var way = WayOf( handle.Axis, middle );
		return ArmFrom( middle + way * UnitsFor( ArrowStartPixels, middle ), way, ArrowPixels - ArrowStartPixels ) is { } arm && !PointsAtEye( arm ) ? arm : null;
	}

	/// <summary>Its middle and its four corners, or null when it is seen from the edge.</summary>
	(Vector2 Middle, Vector2[] Corners)? SquareOf( MoveHandle handle, Vector3 middle )
	{
		if ( MathF.Abs( Vector3.Dot( Side.Along( handle.Axis ), TowardEye( middle ) ) ) < LeastFacing ) return null;
		var one = WayOf( (handle.Axis + 1) % 3, middle );
		var other = WayOf( (handle.Axis + 2) % 3, middle );
		var at = middle + (one + other) * UnitsFor( SquareAwayPixels, middle );
		float half = UnitsFor( SquarePixels / 2, middle );
		var corners = new[] { one + other, one - other, -one - other, other - one }.Select( corner => at + corner * half ).Select( OnScreen ).OfType<Vector2>().ToArray();
		return OnScreen( at ) is { } centre && corners.Length == 4 ? (centre, corners) : null;
	}

	public MoveHandle? MoveHandleAt( Vector2 mouse, Vector3 middle )
	{
		MoveHandle? nearest = null;
		float best = float.MaxValue;
		foreach ( var handle in MoveHandle.All )
		{
			float distance = DistanceTo( handle, middle, mouse );
			if ( distance > (handle.IsSquare ? SquareReachPixels : ArrowReachPixels) * Scale || distance >= best ) continue;
			best = distance;
			nearest = handle;
		}
		return nearest;
	}

	float DistanceTo( MoveHandle handle, Vector3 middle, Vector2 mouse ) =>
		handle.IsSquare ? SquareOf( handle, middle ) is { } square ? (square.Middle - mouse).Length : float.MaxValue
		: ArrowOf( handle, middle ) is { } arrow ? DistanceTo( arrow, mouse ) : float.MaxValue;

	public bool IsOnMiddle( Vector2 mouse, Vector3 middle ) => OnScreen( middle ) is { } at && (at - mouse).Length < MiddlePixels * Scale;

	public void DrawMiddle( Painter hud, Vector3 middle )
	{
		if ( OnScreen( middle ) is not { } at ) return;
		float size = MiddlePixels * 2 * Scale;
		hud.Fill = Color.Transparent;
		hud.Stroke = Sandbox.Stroke.Solid( ringTint, LinePixels / 2 * Scale );
		hud.Rect( new Rect( at - size / 2, size ), size / 2 );
	}

	public void DrawMoveHandle( Painter hud, MoveHandle handle, Vector3 middle, bool lit )
	{
		var tint = lit ? Color.White : TintOf( handle.Axis );
		if ( handle.IsSquare ) DrawSquare( hud, handle, middle, tint );
		else if ( ArrowOf( handle, middle ) is { } arrow ) DrawArrow( hud, arrow, tint, lit );
	}

	void DrawSquare( Painter hud, MoveHandle handle, Vector3 middle, Color tint )
	{
		if ( SquareOf( handle, middle ) is not { } square ) return;
		hud.Fill = tint.WithAlpha( .7f );
		hud.Stroke = Sandbox.Stroke.Solid( ink, EdgePixels * Scale );
		hud.Polygon( square.Corners );
	}

	void DrawArrow( Painter hud, (Vector2 Foot, Vector2 Knob) arrow, Color tint, bool lit )
	{
		var back = (arrow.Foot - arrow.Knob).Normal * (ArrowHeadPixels * Scale * (lit ? LitScale : 1));
		var side = new Vector2( -back.y, back.x ) * .4f;
		DrawLine( hud, arrow.Foot, arrow.Knob + back, tint );
		hud.Fill = tint;
		hud.Stroke = Sandbox.Stroke.Solid( ink, EdgePixels * Scale );
		hud.Polygon( new[] { arrow.Knob, arrow.Knob + back + side, arrow.Knob + back - side } );
	}

	// ---- turning

	public Dial DialAlong( int axis, Vector3 middle ) => new( middle, Side.Along( axis ), UnitsFor( RingPixels, middle ), TintOf( axis ) );
	public Dial DialOn( Piece part ) => new( part.Position, part.Rotation.Up, UnitsFor( RingPixels, part.Position ), TintOf( Side.Upright ) );
	/// <summary>The outer circle, which turns things the way a picture turns.</summary>
	public Dial DialFacing( Vector3 middle ) => new( middle, TowardEye( middle ), UnitsFor( OuterRingPixels, middle ), ringTint );

	/// <summary>The far half of a ring is hidden, as if something round lay inside it.</summary>
	IEnumerable<(Vector2 From, Vector2 To)> RingLines( Dial dial, bool whole )
	{
		const float JustBehind = -.05f;
		var toEye = TowardEye( dial.Middle );
		for ( int i = 0; i < RingSides; i++ )
		{
			var (from, to) = (dial.At( i * 360f / RingSides ), dial.At( (i + 1) * 360f / RingSides ));
			bool seen = whole || Vector3.Dot( from - dial.Middle, toEye ) > JustBehind * dial.Radius;
			if ( seen && OnScreen( from ) is { } start && OnScreen( to ) is { } end ) yield return (start, end);
		}
	}

	public Dial? DialAt( Vector2 mouse, IEnumerable<Dial> dials )
	{
		Dial? nearest = null;
		float best = RingReachPixels * Scale;
		foreach ( var dial in dials )
		{
			float distance = RingLines( dial, whole: false ).Select( line => DistanceTo( line, mouse ) ).DefaultIfEmpty( float.MaxValue ).Min();
			if ( distance >= best ) continue;
			best = distance;
			nearest = dial;
		}
		return nearest;
	}

	/// <summary>How far round the mouse is. Only the difference between two of these means anything.</summary>
	public float? DegreesAt( Dial dial, Vector2 mouse )
	{
		var toEye = TowardEye( dial.Middle );
		if ( MathF.Abs( Vector3.Dot( dial.Axis, toEye ) ) > EdgeOn ) return dial.DegreesAt( camera.ScreenPixelToRay( mouse ) );
		var sweep = Vector3.Cross( dial.Axis, toEye ).Normal * dial.Radius;
		if ( OnScreen( dial.Middle ) is not { } middle || OnScreen( dial.Middle + sweep ) is not { } swept ) return null;
		var along = swept - middle;
		return Vector2.Dot( mouse, along ) / along.LengthSquared * 180 / MathF.PI;
	}

	public void DrawRing( Painter hud, Dial dial, bool lit, bool whole )
	{
		foreach ( var (from, to) in RingLines( dial, whole ) ) DrawLine( hud, from, to, lit ? Color.White : dial.Tint );
	}
}
