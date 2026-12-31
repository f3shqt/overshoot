namespace Overshoot;

/// <summary>Where the grips of a part are on screen. They keep their size at any zoom.</summary>
internal readonly partial struct HandleView( CameraComponent camera )
{
	const float DesignScreenHeight = 1080;
	const float ArmPixels = 64, ShortestArmPixels = 16;
	/// <summary>How far the mouse may wander before a click becomes a drag.</summary>
	public const float ClickPixels = 6;
	/// <summary>From straight above, a height would take no pixels at all.</summary>
	const float LeastUpright = .3f;
	const float KnobReachPixels = 18, RingReachPixels = 9;
	const float KnobPixels = 17, LinePixels = 4, EdgePixels = 2, LitScale = 1.35f;
	const int RingSides = 72;

	static readonly Color ink = new( .05f, .13f, .15f, .8f );
	static readonly Color ringTint = Kit.Ivory, bendTint = Kit.Lamp, boxTint = Kit.Lamp, sizeTint = Kit.Mint;
	static readonly Color lengthTint = new( 1, .36f, .33f ), widthTint = new( .55f, .86f, .3f ), heightTint = new( .36f, .64f, 1 );

	static float Scale => Screen.Height / DesignScreenHeight;

	static Color TintOf( PieceSetting setting ) => setting switch
	{
		PieceSetting.Length => lengthTint,
		PieceSetting.Width => widthTint,
		PieceSetting.Height => heightTint,
		PieceSetting.Size => sizeTint,
		_ => bendTint
	};

	// ---- places

	Vector2? OnScreen( Vector3 point )
	{
		var pixel = camera.PointToScreenPixels( point, out bool behind );
		return behind ? null : pixel;
	}

	float UnitsPerPixel( Vector3 at )
	{
		float depth = Vector3.Dot( at - camera.WorldPosition, camera.WorldRotation.Forward );
		return 2 * depth * MathF.Tan( camera.FieldOfView * MathF.PI / 360 ) / Screen.Height;
	}

	/// <summary>How far something has to rise from this place to look that many pixels further up the screen.</summary>
	public float RiseOf( Vector3 foot, float pixels )
	{
		float upright = camera.WorldRotation.Up.z;
		if ( upright < LeastUpright || OnScreen( foot ) is not { } start ) return pixels * UnitsPerPixel( foot ) / LeastUpright;
		float row = start.y - pixels;
		var level = Vector3.Cross( camera.ScreenPixelToRay( new Vector2( 0, row ) ).Forward, camera.ScreenPixelToRay( new Vector2( Screen.Width, row ) ).Forward );
		return Vector3.Dot( level, camera.WorldPosition - foot ) / level.z;
	}

	(Vector2 Foot, Vector2 Knob)? ArmFrom( Vector3 foot, Vector3 way, float pixels ) =>
		OnScreen( foot ) is { } from && OnScreen( foot + way * (pixels * Scale * UnitsPerPixel( foot )) ) is { } to ? (from, to) : null;

	(Vector2 Foot, Vector2 Knob)? ArmOf( Piece part, Grip grip ) => ArmFrom( part.Pose.PointToWorld( grip.At ), part.Rotation * grip.Pull, ArmPixels );

	public Vector2? KnobOf( Piece part, Grip grip ) => ArmOf( part, grip )?.Knob;

	/// <summary>An arm that points at the eye or away from it cannot be pulled with any precision.</summary>
	static bool PointsAtEye( (Vector2 Foot, Vector2 Knob) arm ) => (arm.Knob - arm.Foot).Length < ShortestArmPixels * Scale;

	(Vector2 Foot, Vector2 Knob)? ArmOf( BBox parts, Side side, float share = 1 )
	{
		var stretch = side.Way * (parts.Size[side.Axis] * (share - 1));
		return ArmFrom( side.MiddleOf( parts ) + stretch, side.Way, ArmPixels );
	}

	/// <param name="share">How long this side would be, compared with now.</param>
	public Vector2? KnobOf( BBox parts, Side side, float share = 1 ) => ArmOf( parts, side, share )?.Knob;

	// ---- the mouse

	public Grip? GripAt( Vector2 mouse, Piece part, IEnumerable<Grip> grips )
	{
		var view = this;
		return NearestKnob( mouse, grips, grip => view.ArmOf( part, grip ) );
	}

	public Side? SideAt( Vector2 mouse, BBox parts, IEnumerable<Side> sides )
	{
		var view = this;
		return NearestKnob( mouse, sides, side => view.ArmOf( parts, side ) );
	}

	static T? NearestKnob<T>( Vector2 mouse, IEnumerable<T> grips, Func<T, (Vector2 Foot, Vector2 Knob)?> armOf ) where T : struct
	{
		T? nearest = null;
		float best = KnobReachPixels * Scale;
		foreach ( var grip in grips )
		{
			if ( armOf( grip ) is not { } arm || PointsAtEye( arm ) ) continue;
			float distance = (arm.Knob - mouse).Length;
			if ( distance >= best ) continue;
			best = distance;
			nearest = grip;
		}
		return nearest;
	}

	public IEnumerable<int> PartsBetween( Vector2 corner, Vector2 opposite, Course course )
	{
		var box = Between( corner, opposite );
		foreach ( int id in course.Pieces.Keys )
			if ( ZoneBody.Visible || !course.Pieces[id].Info.Zone )
				if ( OnScreen( course.BoundsOf( id ).Center ) is { } middle && box.IsInside( middle ) ) yield return id;
	}

	static Rect Between( Vector2 corner, Vector2 opposite )
	{
		var low = Vector2.Min( corner, opposite );
		return new( low, Vector2.Max( corner, opposite ) - low );
	}

	static float DistanceTo( (Vector2 From, Vector2 To) line, Vector2 point )
	{
		var along = line.To - line.From;
		float share = along.LengthSquared < .01f ? 0 : Math.Clamp( Vector2.Dot( point - line.From, along ) / along.LengthSquared, 0, 1 );
		return (line.From + along * share - point).Length;
	}

	// ---- drawing

	public void DrawGrip( Painter hud, Piece part, Grip grip, bool lit ) => DrawArm( hud, ArmOf( part, grip ), grip.Setting, lit );
	public void DrawSide( Painter hud, BBox parts, Side side, bool lit ) => DrawArm( hud, ArmOf( parts, side ), side.Setting, lit );

	void DrawArm( Painter hud, (Vector2 Foot, Vector2 Knob)? shown, PieceSetting setting, bool lit )
	{
		if ( shown is not { } arm || PointsAtEye( arm ) ) return;
		var tint = lit ? Color.White : TintOf( setting );
		DrawLine( hud, arm.Foot, arm.Knob, tint );
		DrawKnob( hud, arm.Knob, tint, lit, round: PieceOption.Bends( setting ) );
	}

	public void DrawBox( Painter hud, Vector2 corner, Vector2 opposite )
	{
		hud.Fill = boxTint.WithAlpha( .12f );
		hud.Stroke = Sandbox.Stroke.Solid( boxTint, EdgePixels * Scale );
		hud.Rect( Between( corner, opposite ) );
	}

	void DrawLine( Painter hud, Vector2 from, Vector2 to, Color tint )
	{
		hud.Stroke = Sandbox.Stroke.Solid( ink, (LinePixels + EdgePixels) * Scale );
		hud.Line( from, to );
		hud.Stroke = Sandbox.Stroke.Solid( tint, LinePixels * Scale );
		hud.Line( from, to );
	}

	void DrawKnob( Painter hud, Vector2 at, Color tint, bool lit, bool round )
	{
		float size = KnobPixels * Scale * (lit ? LitScale : 1);
		var box = new Rect( at - size / 2, size );
		hud.Fill = tint;
		hud.Stroke = Sandbox.Stroke.Solid( ink, EdgePixels * Scale );
		hud.Rect( box, round ? size / 2 : 2 * Scale );
	}
}
