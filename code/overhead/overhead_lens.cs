namespace Overshoot;

/// <summary>Where the overhead camera looks: a point on the course, seen from a distance at an angle.
/// Plain math without the scene. Yaw is never wrapped, so easing always turns the short way it was asked to.</summary>
public readonly record struct OverheadLens( Vector3 Focus, float Yaw, float Pitch, float Distance )
{
	public const float Nearest = 300, Farthest = 9000, Lowest = 15, Highest = 89;
	/// <summary>Degrees up and down. About 48 across on a 16:9 screen, which makes the course look like a model.</summary>
	public const float Fov = 28;
	const float Notch = .84f, DragDegrees = .22f, Room = 40;

	public Rotation Rotation => Rotation.From( Pitch, Yaw, 0 );
	public Vector3 Eye => Focus - Rotation.Forward * Distance;

	/// <summary>Move is forward and left as seen on screen. Zoomed out the same key covers more ground.</summary>
	public OverheadLens Pan( Vector3 move, float dt )
	{
		move = move.WithZ( 0 );
		if ( move.Length > 1 ) move = move.Normal;
		return this with { Focus = Focus + Rotation.FromYaw( Yaw ) * move * ((200 + Distance * .85f) * dt) };
	}

	/// <summary>Scale the picture about a point of the course, so that point stays under the mouse.</summary>
	public OverheadLens Zoom( Vector3 at, float notches )
	{
		float next = Math.Clamp( Distance * MathF.Pow( Notch, notches ), Nearest, Farthest );
		return this with { Focus = at + (Focus - at) * (next / Distance), Distance = next };
	}

	/// <summary>A middle mouse drag, in pixels of a 1080 line screen.</summary>
	public OverheadLens Orbit( Vector2 drag ) =>
		this with { Yaw = Yaw - drag.x * DragDegrees, Pitch = Math.Clamp( Pitch + drag.y * DragDegrees, Lowest, Highest ) };

	public OverheadLens Turn( int quarters ) => this with { Yaw = Yaw + 90 * quarters };

	/// <summary>Keep the focus over the course.</summary>
	public OverheadLens Within( float extent ) =>
		this with { Focus = new( Math.Clamp( Focus.x, -extent, extent ), Math.Clamp( Focus.y, -extent, extent ), Focus.z ) };

	/// <summary>Ease towards another lens. Everything moves in step, so a zoom holds its point the whole way.
	/// It ends exactly on the goal.</summary>
	public OverheadLens Toward( OverheadLens goal, float rate, float dt )
	{
		float a = 1 - MathF.Exp( -rate * dt );
		var next = new OverheadLens( Vector3.Lerp( Focus, goal.Focus, a ), Yaw + (goal.Yaw - Yaw) * a, Pitch + (goal.Pitch - Pitch) * a, Distance + (goal.Distance - Distance) * a );
		bool there = (next.Focus - goal.Focus).Length < .02f && MathF.Abs( next.Yaw - goal.Yaw ) < .005f &&
			MathF.Abs( next.Pitch - goal.Pitch ) < .005f && MathF.Abs( next.Distance - goal.Distance ) < .02f;
		return there ? goal : next;
	}

	/// <summary>The ray through a pixel of a screen this size.</summary>
	public static Ray Through( Vector3 eye, Rotation turn, Vector2 pixel, Vector2 screen, float fov = Fov )
	{
		if ( screen.x < 1 || screen.y < 1 ) return new Ray( eye, turn.Forward );
		float half = MathF.Tan( fov * MathF.PI / 360 );
		float right = (pixel.x / screen.x * 2 - 1) * half * screen.x / screen.y, up = (1 - pixel.y / screen.y * 2) * half;
		return new Ray( eye, (turn.Forward + turn.Right * right + turn.Up * up).Normal );
	}

	/// <summary>The same place, or straight above it where it would be under the ground, in the sea or inside a part.</summary>
	public static Vector3 Clear( Course course, Vector3 eye )
	{
		var ground = course.Ground;
		for ( int i = 0; i < 5; i++ )
		{
			var p = eye + (i == 0 ? Vector3.Zero : Rotation.FromYaw( i * 90 ).Forward * Room);
			if ( ground.Solid( p ) ) eye.z = MathF.Max( eye.z, ground.HeightAt( p ) + Room );
		}
		eye.z = MathF.Max( eye.z, (course.Preset.Water ?? course.Preset.KillZ) + Room );
		for ( int i = 0; i < 64; i++ )
		{
			var box = BBox.FromPositionAndSize( eye, Room );
			float top = float.MinValue;
			foreach ( var p in course.Near( box ) )
				if ( Solids.Overlap( p, box ) ) top = MathF.Max( top, course.BoundsOf( p.Id ).Maxs.z );
			if ( top == float.MinValue ) break;
			eye.z = top + Room;
		}
		return eye;
	}
}

/// <summary>The height structures are placed at in the air, in the same layers the parts use.</summary>
public static class WorkLevel
{
	public const float Step = Placing.Layer;

	/// <summary>The lowest height to build on here.</summary>
	public static float Floor( Course course, Vector3 at ) => course.Ground.Solid( at ) ? course.Ground.HeightAt( at ) : course.Preset.KillZ + 100;

	/// <summary>Null means the ground.</summary>
	public static float? Above( float ground, float height, float ceiling ) =>
		height <= LayerUnder( ground ) ? null : MathF.Min( height, LayerUnder( ceiling - Step ) );

	static float LayerUnder( float height ) => MathF.Floor( height / Step + .001f ) * Step;

	/// <summary>Null means the ground. The first step up from it is the next whole layer.</summary>
	public static float? Move( float? now, float ground, int steps, float ceiling )
	{
		if ( steps == 0 ) return now;
		float floor = LayerUnder( ground );
		float from = now is float level ? MathF.Round( level / Step ) * Step : floor;
		// Over a hill that is higher than the level, start again from the hill.
		if ( steps > 0 ) from = MathF.Max( from, floor );
		return Above( ground, from + steps * Step, ceiling );
	}
}
