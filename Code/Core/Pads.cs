namespace Overshoot;

/// <summary>The one set of rules for strips, pads and plates. The runner and the buggy both use it.</summary>
public static class Pads
{
	public const float StripGain = 240, StripFloor = 560, StripCap = 1800;
	public const float LaunchFloor = 700, LaunchGain = 250, LaunchCap = 2400, LaunchLift = 330;
	public const float JumpLift = 620;
	public const float ReboundPush = 460, ReboundLift = 300;

	/// <summary>True for parts that throw the rider off the ground.</summary>
	public static bool Launches( PieceKind kind ) => kind is PieceKind.JumpPad or PieceKind.LaunchPad or PieceKind.Rebound;

	/// <summary>Velocity after one entry. Sideways speed is always kept and a faster approach is never slowed.</summary>
	public static Vector3 Velocity( PieceKind kind, Rotation pose, Vector3 v )
	{
		var forward = pose.Forward;
		var up = pose.Up;
		float along = Vector3.Dot( v, forward ), out_ = Vector3.Dot( v, up );
		switch ( kind )
		{
			case PieceKind.BoostStrip:
			{
				// Against the arrow a strip only takes the edge off. It never snaps the rider round.
				float next = along < -60 ? along + StripGain : MathF.Max( StripFloor, along + StripGain );
				next = MathF.Max( along, MathF.Min( StripCap, next ) );
				return v + forward * (next - along);
			}
			case PieceKind.LaunchPad:
			{
				float next = MathF.Max( along, MathF.Min( LaunchCap, MathF.Max( LaunchFloor, along + LaunchGain ) ) );
				return v + forward * (next - along) + up * (MathF.Max( LaunchLift, out_ ) - out_);
			}
			case PieceKind.JumpPad:
				return v + up * (MathF.Max( JumpLift, out_ ) - out_);
			case PieceKind.Rebound:
			{
				// Speed into the wall comes straight back out. The plate adds a little lift for the next catch.
				float back = MathF.Max( ReboundPush, MathF.Abs( out_ ) );
				var next = v + up * (back - out_);
				return next.WithZ( MathF.Max( next.z, ReboundLift ) );
			}
			default: return v;
		}
	}

	/// <summary>Swept contact between a moving box and a plate. Positions are the box centre.</summary>
	public static bool Contact( Piece pad, Vector3 from, Vector3 to, Rotation body, Vector3 half )
	{
		var size = pad.Info.Size;
		var inverse = pad.Rotation.Inverse;
		var a = inverse * (from - pad.Position);
		var b = inverse * (to - pad.Position);
		float Reach( Vector3 axis ) => MathF.Abs( Vector3.Dot( axis, body.Forward ) ) * half.x +
			MathF.Abs( Vector3.Dot( axis, body.Left ) ) * half.y + MathF.Abs( Vector3.Dot( axis, body.Up ) ) * half.z;
		// A third of the body has to be over the plate. Depth uses the real support distance.
		var grow = new Vector3( Reach( pad.Rotation.Forward ), Reach( pad.Rotation.Left ), 0 ) * .35f;
		float height = Reach( pad.Rotation.Up );
		var low = new Vector3( -size.x / 2 - grow.x, -size.y / 2 - grow.y, height - 14 );
		var high = new Vector3( size.x / 2 + grow.x, size.y / 2 + grow.y, height + 5 );
		float start = 0, end = 1;
		for ( int i = 0; i < 3; i++ )
		{
			float p = a[i], d = b[i] - p;
			if ( MathF.Abs( d ) < 1e-5f )
			{
				if ( p < low[i] || p > high[i] ) return false;
				continue;
			}
			float t0 = (low[i] - p) / d, t1 = (high[i] - p) / d;
			if ( t0 > t1 ) (t0, t1) = (t1, t0);
			start = MathF.Max( start, t0 );
			end = MathF.Min( end, t1 );
			if ( start > end ) return false;
		}
		return true;
	}
}

/// <summary>Fires each plate once per entry. A plate re-arms after the rider has been clear of it for a moment.</summary>
public sealed class PadLatch
{
	const float Rearm = .15f;
	readonly Dictionary<int, float> held = new();
	readonly List<int> done = new();

	public void Clear() => held.Clear();

	/// <summary>Test the travelled path. Returns the kinds fired, strongest last, and updates velocity.</summary>
	public bool Step( Course course, Vector3 from, Vector3 to, Rotation body, Vector3 half, float dt, ref Vector3 velocity, out PieceKind fired )
	{
		fired = default;
		bool any = false;
		done.Clear();
		foreach ( var id in held.Keys.ToArray() )
			if ( (held[id] -= dt) <= 0 ) done.Add( id );
		foreach ( var id in done ) held.Remove( id );
		var middle = (from + to) / 2;
		float reach = (to - from).Length / 2 + half.Length + 110;
		foreach ( var pad in course.Near( middle, reach ).Where( p => p.Info.Pad )
			.OrderBy( p => (p.Position - from).LengthSquared ).ToArray() )
		{
			if ( !Pads.Contact( pad, from, to, body, half ) ) continue;
			bool fresh = !held.ContainsKey( pad.Id );
			held[pad.Id] = Rearm;
			if ( !fresh ) continue;
			velocity = Pads.Velocity( pad.Kind, pad.Rotation, velocity );
			if ( !any || Pads.Launches( pad.Kind ) ) fired = pad.Kind;
			any = true;
		}
		return any;
	}
}
