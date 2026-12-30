namespace Overshoot;

/// <summary>Draws one friend's intentions on this machine: their preview, the parts they hold, their brush, a pin where
/// they look and, while they are overhead, a small survey drone where they look from. None of it can be hit by a trace.</summary>
public sealed class PresenceView : Component
{
	const float Patience = 20, FadeTime = 1.5f, FlashTime = .45f;
	const string Glass = "materials/dev/primary_white_emissive_trans.vmat";
	const int RingSides = 48;

	public RiderPresence Source { get; private set; }
	/// <summary>Where the name goes, and how strongly it shows.</summary>
	public Vector3 NameAt { get; private set; }
	public float NameAlpha { get; private set; }

	/// <summary>A see-through part: a dark body with bright edges, so it is never mistaken for one's own preview.</summary>
	sealed class Shape
	{
		public PieceKind Kind;
		public GameObject Root;
		public ModelRenderer Body, Lines;

		public Shape( GameObject parent, PieceKind kind )
		{
			Kind = kind;
			Root = Kit.Child( parent, "Friend preview", Vector3.Zero, Rotation.Identity );
			Body = PieceArt.GlassBody( Root, kind );
			Lines = PieceArt.Outline( Root, kind, true );
		}

		public void Tint( Color colour, float body, float lines )
		{
			Body.Tint = new Color( colour.r * .5f, colour.g * .5f, colour.b * .5f, body );
			Lines.Tint = colour.WithAlpha( lines );
		}
	}

	readonly List<Shape> shapes = new();
	readonly Dictionary<int, ModelRenderer> held = new();
	readonly List<(Shape Shape, float Left)> flashes = new();
	readonly Vector3[] circle = new Vector3[RingSides + 1];
	Shape bulk;
	GameObject pin, drone;
	Stroke sight, ring;
	Session session;
	Vector3 eye, point;
	Rotation facing = Rotation.Identity;
	bool flying, pointing, close;
	float pinSize;

	public static PresenceView Attach( RiderPresence source )
	{
		var go = new GameObject( true, "Friend" ) { NetworkMode = NetworkMode.Never };
		var view = go.AddComponent<PresenceView>();
		view.Source = source;
		return view;
	}

	protected override void OnUpdate()
	{
		if ( !Source.IsValid() || !Source.Rider.IsValid() ) { GameObject.Destroy(); return; }
		Listen();
		var camera = session.IsValid() ? session.Camera : null;
		if ( !camera.IsValid() || session.Course == null ) return;
		var state = Source.State;
		var colour = Source.Colour;
		float there = Math.Clamp( 1 - (Source.Still - Patience) / FadeTime, 0, 1 );
		var mine = camera.WorldPosition;

		Preview( state, colour, there );
		Hold( state, colour );
		Brush( state, colour, there, mine );
		Drone( state, colour, mine );
		Pointer( state, colour, there, camera );
		Flash( colour );
	}

	protected override void OnDestroy()
	{
		if ( session.IsValid() ) session.Committed -= Built;
		foreach ( var mark in held.Values ) if ( mark.IsValid() ) mark.GameObject.Destroy();
		held.Clear();
	}

	void Listen()
	{
		var now = Session.Current;
		if ( now == session ) return;
		if ( session.IsValid() ) session.Committed -= Built;
		session = now;
		if ( session.IsValid() ) session.Committed += Built;
	}

	static float Ease( float rate ) => 1 - MathF.Exp( -rate * Time.Delta );

	// ---- what they are about to build

	void Preview( PresenceState state, Color colour, float there )
	{
		var parts = state.Parts;
		float strength = .35f + .65f * there;
		for ( int i = 0; i < parts.Length; i++ )
		{
			var p = parts[i];
			bool fresh = i >= shapes.Count;
			if ( fresh ) shapes.Add( new( GameObject, p.Kind ) );
			else if ( shapes[i].Kind != p.Kind )
			{
				shapes[i].Root.Destroy();
				shapes[i] = new( GameObject, p.Kind );
				fresh = true;
			}
			var root = shapes[i].Root;
			fresh |= !root.Enabled;
			root.Enabled = true;
			// Slides between grid places, but jumps when it goes somewhere else altogether.
			fresh |= (root.WorldPosition - p.Position).Length > 400;
			root.WorldPosition = fresh ? p.Position : Vector3.Lerp( root.WorldPosition, p.Position, Ease( 22 ) );
			root.WorldRotation = fresh ? p.Rotation : Rotation.Slerp( root.WorldRotation, p.Rotation, Ease( 22 ) );
			shapes[i].Tint( colour, .42f * strength, .95f * strength );
		}
		for ( int i = parts.Length; i < shapes.Count; i++ ) shapes[i].Root.Enabled = false;

		if ( state.Bulk is not BBox box ) { if ( bulk != null ) bulk.Root.Enabled = false; return; }
		bulk ??= new( GameObject, PieceKind.Block );
		var size = box.Maxs - box.Mins;
		bulk.Root.Enabled = true;
		bulk.Root.WorldPosition = ((box.Mins + box.Maxs) / 2).WithZ( box.Mins.z );
		bulk.Root.WorldScale = new Vector3( MathF.Max( 1, size.x ), MathF.Max( 1, size.y ), MathF.Max( 1, size.z ) ) / PieceInfo.Of( PieceKind.Block ).Size;
		bulk.Tint( colour, .3f * strength, .95f * strength );
	}

	/// <summary>Finished parts in their hands wear their colour. If two people take the same part both see it, and the
	/// host lets the first one have it.</summary>
	void Hold( PresenceState state, Color colour )
	{
		var course = CourseView.Current;
		foreach ( int id in held.Keys.ToArray() )
			if ( !held[id].IsValid() || Array.IndexOf( state.Held, id ) < 0 )
			{
				if ( held[id].IsValid() ) held[id].GameObject.Destroy();
				held.Remove( id );
			}
		if ( !course.IsValid() ) return;
		foreach ( int id in state.Held )
		{
			if ( held.ContainsKey( id ) || course.ObjectOf( id ) is not { } go || session.Course.Find( id ) is not Piece piece ) continue;
			var mark = PieceArt.Outline( go, piece.Kind, false );
			mark.Tint = colour;
			// A hair larger than my own outline, which may be on the same part.
			mark.GameObject.LocalScale = Vector3.One * 1.012f;
			held[id] = mark;
		}
	}

	void Brush( PresenceState state, Color colour, float there, Vector3 mine )
	{
		if ( state.Ring is not Vector3 middle || there <= 0 ) { ring?.Hide(); return; }
		ring ??= new( GameObject, "Brush" );
		var ground = session.Course.Ground;
		for ( int i = 0; i <= RingSides; i++ )
		{
			float a = i * MathF.Tau / RingSides;
			var p = middle + new Vector3( MathF.Cos( a ), MathF.Sin( a ), 0 ) * state.Radius;
			circle[i] = p.WithZ( ground.HeightAt( p ) + 3 );
		}
		float far = (middle - mine).Length;
		ring.Draw( circle, colour.WithAlpha( .95f * there ), Width( far, 3 ), far );
	}

	// ---- where they are and where they look

	/// <summary>World width of a few pixels on a 1080 line screen, never thinner than a drawn line.</summary>
	float Width( float distance, float pixels ) => MathF.Max( .8f, pixels * PixelAt( distance ) );

	float PixelAt( float distance )
	{
		float fov = Math.Clamp( session.Camera.FieldOfView, 5, 120 );
		return 2 * distance * MathF.Tan( fov * MathF.PI / 360 ) / 1080;
	}

	void Drone( PresenceState state, Color colour, Vector3 mine )
	{
		if ( !state.Overhead )
		{
			flying = false;
			if ( drone.IsValid() ) drone.Enabled = false;
			sight?.Hide();
			return;
		}
		var look = Rotation.From( state.Pitch, state.Yaw, 0 );
		if ( !flying )
		{
			// It takes off from the rider's head.
			flying = true;
			eye = Source.Rider.WorldPosition + Vector3.Up * 90;
			facing = look;
		}
		eye = Vector3.Lerp( eye, state.Eye, Ease( 9 ) );
		facing = Rotation.Slerp( facing, look, Ease( 9 ) );
		if ( !drone.IsValid() )
		{
			drone = Kit.Child( GameObject, "Survey drone", Vector3.Zero, Rotation.Identity );
			drone.AddComponent<ModelRenderer>().Model = SurveyDrone.For( Source.Rider.Slot );
		}
		float away = (eye - mine).Length;
		// From above two cameras often share the same air. Give way before it covers the view.
		float room = BuildView.Overhead ? 700 : 140;
		close = close ? away < room * 1.2f : away < room;
		drone.Enabled = !close;
		drone.WorldScale = Vector3.One * Math.Clamp( away / 1400, 1, 4 );
		drone.WorldPosition = eye + Vector3.Up * (4 * MathF.Sin( Time.Now * 2.1f + Source.Rider.Slot ));
		// The body stays level. Only the camera under it looks down, which the sight line shows better.
		drone.WorldRotation = Rotation.From( Math.Clamp( state.Pitch * .15f, 0, 14 ), facing.Angles().yaw, 0 );
	}

	void Pointer( PresenceState state, Color colour, float there, CameraComponent camera )
	{
		bool tell = state.Look != null && there > 0 && (state.Overhead || state.Hand != PresenceState.Empty || BuildView.Overhead);
		if ( state.Look is Vector3 to )
		{
			point = pointing && (point - to).Length < 3000 ? Vector3.Lerp( point, to, Ease( 14 ) ) : to;
			pointing = true;
		}
		else pointing = false;

		var mine = camera.WorldPosition;
		float away = (point - mine).Length, clear = 0;
		if ( tell )
		{
			var spot = camera.PointToScreenNormal( point, out bool behind );
			var aim = BuildView.Overhead ? Mouse.Position / new Vector2( MathF.Max( 1, Screen.Width ), MathF.Max( 1, Screen.Height ) ) : new Vector2( .5f, .5f );
			var gap = spot - aim;
			gap.x *= Screen.Aspect;
			// Never under my own crosshair or mouse.
			clear = behind ? 0 : Math.Clamp( (gap.Length - .035f) / .05f, 0, 1 ) * there;
		}
		pinSize += (clear - pinSize) * Ease( 12 );
		bool show = tell && pinSize > .04f;
		if ( !pin.IsValid() && show )
		{
			pin = Kit.Child( GameObject, "Pin", Vector3.Zero, Rotation.Identity );
			var draw = pin.AddComponent<ModelRenderer>();
			draw.Model = SurveyDrone.Pin( Source.Rider.Slot );
			draw.RenderType = ModelRenderer.ShadowRenderType.Off;
		}
		float scale = Math.Clamp( PixelAt( away ) * 30 / SurveyDrone.PinHeight, .25f, 12 );
		if ( pin.IsValid() )
		{
			pin.Enabled = show;
			// It shrinks away instead of going see-through, so it is solid whenever it is there.
			pin.WorldScale = Vector3.One * (scale * MathF.Max( .05f, pinSize ));
			pin.WorldPosition = point + Vector3.Up * 2;
			pin.WorldRotation = Rotation.FromYaw( 45 );
		}

		// Without a pin the name goes over the rider, but only from above. On foot the name tags do that.
		var head = Source.Rider.WorldPosition + Vector3.Up * 88;
		NameAt = show ? point + Vector3.Up * (scale * SurveyDrone.PinHeight + 2) : head;
		NameAlpha = show ? pinSize : BuildView.Overhead && !Source.Rider.Vehicle.IsValid() ? .9f : 0;

		bool line = state.Overhead && tell && !close && Distance( mine, eye, point ) > (BuildView.Overhead ? 260 : 90);
		if ( !line ) { sight?.Hide(); return; }
		sight ??= new( GameObject, "Sight line" );
		float middle = ((eye + point) / 2 - mine).Length;
		sight.Draw( new[] { eye, point }, colour.WithAlpha( .6f * there ), Width( middle, 3 ), middle, .22f );
	}

	static float Distance( Vector3 p, Vector3 a, Vector3 b )
	{
		var way = b - a;
		float t = way.LengthSquared < 1 ? 0 : Math.Clamp( Vector3.Dot( p - a, way ) / way.LengthSquared, 0, 1 );
		return (a + way * t - p).Length;
	}

	// ---- a part of theirs arrives

	void Built( Change change )
	{
		if ( !Source.IsValid() || !Source.Rider.IsValid() || change.Author != Source.Rider.Slot ) return;
		foreach ( var p in change.Added.Take( PresenceState.MaxParts ) )
		{
			if ( p.Kind == PieceKind.Buggy || flashes.Count >= PresenceState.MaxParts * 2 ) continue;
			var shape = new Shape( GameObject, p.Kind );
			shape.Root.WorldPosition = p.Position;
			shape.Root.WorldRotation = p.Rotation;
			shape.Root.WorldScale = Vector3.One * 1.006f;
			flashes.Add( (shape, FlashTime) );
		}
	}

	void Flash( Color colour )
	{
		for ( int i = flashes.Count - 1; i >= 0; i-- )
		{
			var (shape, left) = flashes[i];
			left -= Time.Delta;
			if ( left <= 0 )
			{
				shape.Root.Destroy();
				flashes.RemoveAt( i );
				continue;
			}
			float a = left / FlashTime;
			shape.Body.Tint = colour.WithAlpha( .55f * a * a );
			shape.Lines.Tint = colour.WithAlpha( a );
			flashes[i] = (shape, left);
		}
	}
}
