namespace Overshoot;

/// <summary>The one set of rules for strips, pads and plates.</summary>
public static class Pads
{
	public const float StripGain = 240, StripCap = 1800;
	/// <summary>A strip treats anyone slower than this as if they were running.</summary>
	const float StripBase = 320;
	public const float LaunchFloor = 700, LaunchHeight = 68.0625f, JumpHeight = 240.25f;
	const float LaunchGain = 250, LaunchCap = 2400;
	public const float ReboundPush = 460, ReboundLift = 300;
	/// <summary>Slower than this there is no direction of travel to push along.</summary>
	const float Still = 40;

	/// <summary>True for parts that throw the rider off the ground.</summary>
	public static bool Launches( PieceKind kind ) => kind is PieceKind.JumpPad or PieceKind.LaunchPad or PieceKind.LaunchPadAnyWay or PieceKind.Rebound;

	public static bool IsStrip( PieceKind kind ) => kind is PieceKind.BoostStrip or PieceKind.BoostStripAnyWay;

	public static float LiftFor( float height ) => MathF.Sqrt( 2 * Ride.Gravity * height );

	/// <summary>Velocity after one entry. Sideways speed is always kept and a faster approach is never slowed.</summary>
	public static Vector3 Velocity( Piece pad, Vector3 v )
	{
		var forward = pad.Rotation.Forward;
		var up = pad.Rotation.Up;
		switch ( pad.Kind )
		{
			case PieceKind.BoostStrip: return Boosted( v, forward, pad.Value( PieceSetting.Speed ) );
			case PieceKind.BoostStripAnyWay: return Travel( v, up ) is Vector3 way ? Boosted( v, way, pad.Value( PieceSetting.Speed ) ) : v;
			case PieceKind.JumpPad: return Lifted( v, up, pad.Value( PieceSetting.Throw ) );
			case PieceKind.LaunchPad: return Lifted( Shoved( v, forward, pad.Value( PieceSetting.Speed ) ), up, pad.Value( PieceSetting.Throw ) );
			case PieceKind.LaunchPadAnyWay:
				return Lifted( Travel( v, up ) is Vector3 heading ? Shoved( v, heading, pad.Value( PieceSetting.Speed ) ) : v, up, pad.Value( PieceSetting.Throw ) );
			case PieceKind.Rebound:
			{
				// Speed into the wall comes straight back out. The plate adds a little lift for the next catch.
				float into = Vector3.Dot( v, up );
				var next = v + up * (MathF.Max( ReboundPush, MathF.Abs( into ) ) - into);
				return next.WithZ( MathF.Max( next.z, ReboundLift ) );
			}
			default: return v;
		}
	}

	static Vector3? Travel( Vector3 v, Vector3 up )
	{
		var along = v - up * Vector3.Dot( v, up );
		return along.Length < Still ? null : along.Normal;
	}

	static Vector3 Boosted( Vector3 v, Vector3 way, float gain )
	{
		float along = Vector3.Dot( v, way );
		// Against the arrow a strip only takes the edge off. It never snaps the rider round.
		float next = along < -60 ? along + gain : MathF.Max( StripBase, along ) + gain;
		return v + way * (MathF.Max( along, MathF.Min( StripCap, next ) ) - along);
	}

	static Vector3 Shoved( Vector3 v, Vector3 way, float speed )
	{
		float along = Vector3.Dot( v, way );
		return v + way * (MathF.Max( along, MathF.Min( LaunchCap, MathF.Max( speed, along + LaunchGain ) ) ) - along);
	}

	static Vector3 Lifted( Vector3 v, Vector3 up, float height )
	{
		float rising = Vector3.Dot( v, up );
		return v + up * (MathF.Max( LiftFor( height ), rising ) - rising);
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
		return Solids.Crosses( new BBox( low, high ), a, b );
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
			velocity = Pads.Velocity( pad, velocity );
			if ( !any || Pads.Launches( pad.Kind ) ) fired = pad.Kind;
			any = true;
		}
		return any;
	}
}
