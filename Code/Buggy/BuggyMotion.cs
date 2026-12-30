namespace Overshoot;

public readonly record struct RoadHit( float Height, Vector3 Normal );
public readonly record struct WallHit( float Fraction, Vector3 Normal, bool Inside );

/// <summary>Everything the driving model may ask about the world. The game answers with traces, the checks with plain geometry.</summary>
public interface IRoad
{
	/// <summary>Straight down. False when nothing is there or the ray starts inside something.</summary>
	bool Probe( Vector3 top, float depth, out RoadHit hit );
	/// <summary>Move a box, centre to centre, without turning it. False when the way is clear.</summary>
	bool Sweep( Vector3 from, Vector3 to, Rotation pose, Vector3 half, out WallHit hit );
}

/// <summary>Arcade driving with no scene access. Position is the point on the road under the middle of the car.
/// The tyres find the road plane, the speed always runs along the surface, and leaving the surface is real ballistics.</summary>
public sealed class BuggyMotion
{
	// Engine and brakes, in/s and in/s².
	public const float Gravity = 800, TopSpeed = 710, Engine = 560, ReverseSpeed = 260, ReverseEngine = 460;
	public const float Brake = 720, HandBrake = 330, Coast = 120, ParkingBrake = 520;
	/// <summary>Speed from pads bleeds away gently instead of being cut.</summary>
	public const float OverDrag = 45, OverDragRate = .06f;
	// Steering. The wheel winds on slower than it recentres, and the turn tightens less at speed.
	public const float WindOn = 5, Recentre = 11, TightRadius = 100, SpeedRadius = 560;
	public const float Grip = 10, FastGrip = 5, HandBrakeGrip = 1.5f, AirYaw = 32, AirPush = 140;
	/// <summary>How fast the road may fall away before the car leaves it.</summary>
	public const float Stick = 110;
	public const float Steepest = .55f;
	public const float Lip = 13, WheelX = 30, WheelY = 17;
	const float Travel = 6, LongestStep = .01f;
	/// <summary>The cabin starts above the lips that the tyres can climb, so a 25 inch step stops it.</summary>
	public static readonly Vector3 Cabin = new( 38, 21.5f, 18 );
	public const float CabinMiddle = 13 + 18;
	/// <summary>The whole car, for pads.</summary>
	public static readonly Vector3 Half = new( 38, 22, 23.5f );

	public IRoad Road { get; set; }
	/// <summary>Supplies the pads. May be null.</summary>
	public Course Course { get; set; }
	public Vector3 Position { get; private set; }
	/// <summary>The exact pose used for contact. <see cref="Body"/> is the sprung one to draw.</summary>
	public Rotation Rotation { get; private set; } = Rotation.Identity;
	public Vector3 Velocity { get; private set; }
	public Vector3 Normal { get; private set; } = Vector3.Up;
	public float Yaw { get; private set; }
	/// <summary>-1 right to 1 left.</summary>
	public float Wheel { get; private set; }
	public bool Airborne { get; private set; } = true;
	public float AirTime { get; private set; }
	public float Forward => Vector3.Dot( Velocity, Rotation.Forward );
	/// <summary>Seconds without a way to move. The owner of the car should rescue it after a moment.</summary>
	public float Trapped { get; private set; }
	public Vector3 SafePosition { get; private set; }
	public float SafeYaw { get; private set; }
	public Action<PieceKind> Fired { get; set; }
	public Action<float> Landed { get; set; }
	public Transform Body => new( Position + lag, Pose( Yaw, soft ) );

	readonly PadLatch latch = new();
	readonly bool[] on = new bool[4];
	readonly float[] ground = new float[4], plane = new float[4];
	readonly Vector3[] offset = new Vector3[4], normals = new Vector3[4];
	RoadHit middle;
	bool centred;
	Vector3 soft = Vector3.Up, nextSafe;
	Vector3 lag;
	float lagSpeed, lift, slick, tip, rise, safeAge, nextYaw;
	float throttle, steer;
	bool brake, parked;

	public void Place( Vector3 position, float yaw, Vector3 velocity = default, bool airborne = true )
	{
		Position = position;
		Yaw = yaw;
		Velocity = velocity;
		Normal = soft = Vector3.Up;
		Rotation = Pose( yaw, Vector3.Up );
		Airborne = airborne;
		lag = Vector3.Zero;
		AirTime = Trapped = lagSpeed = lift = slick = tip = rise = Wheel = safeAge = 0;
		SafePosition = nextSafe = position;
		SafeYaw = nextYaw = yaw;
		latch.Clear();
	}

	/// <summary>Take over a car that another machine was driving.</summary>
	public void Adopt( Transform pose, Vector3 velocity, float wheel )
	{
		var forward = pose.Rotation.Forward;
		Place( pose.Position, MathF.Atan2( forward.y, forward.x ) * 180 / MathF.PI, velocity );
		var up = pose.Rotation.Up;
		if ( up.z > Steepest ) soft = up;
		Rotation = Pose( Yaw, soft );
		Wheel = wheel;
	}

	/// <summary>The road may have changed. Fall on to whatever is there now.</summary>
	public void Loosen() => Airborne = true;

	public static Rotation Pose( float yaw, Vector3 up )
	{
		var flat = Rotation.FromYaw( yaw ).Forward;
		return Rotation.LookAt( Along( flat, up ), up );
	}

	/// <summary>The same heading seen from above, lying in the plane.</summary>
	static Vector3 Along( Vector3 flat, Vector3 up ) => flat.WithZ( -(flat.x * up.x + flat.y * up.y) / MathF.Max( .1f, up.z ) ).Normal;

	static Vector3 Onto( Vector3 v, Vector3 n ) => v - n * Vector3.Dot( v, n );

	public void Tick( float gas, float turn, bool handbrake, float dt, bool empty = false )
	{
		if ( Road == null || !(dt > 0) ) return;
		throttle = Math.Clamp( gas, -1, 1 );
		steer = Math.Clamp( turn, -1, 1 );
		brake = handbrake;
		parked = empty;
		float left = MathF.Min( dt, .1f );
		for ( int i = 0; i < 120 && left > 1e-6f; i++ )
		{
			// Every contact sample stays closer together than a pad edge, whatever the speed.
			float step = MathF.Min( left, MathF.Min( LongestStep, Travel / (Velocity.Length + 1) ) );
			left -= step;
			Wind( step );
			slick = MathF.Max( 0, slick - step );
			if ( Airborne ) AirStep( step );
			else RoadStep( step );
			Spring( step );
			Remember( step );
		}
	}

	void Wind( float dt )
	{
		// Turning back through the centre counts as recentring until the wheel gets there.
		bool back = steer == 0 || steer * Wheel < 0 || MathF.Abs( steer ) < MathF.Abs( Wheel );
		float target = steer * Wheel < 0 && MathF.Abs( Wheel ) > .02f ? 0 : steer;
		if ( target == 0 && steer != 0 ) target = steer * .15f;
		Wheel += (target - Wheel) * (1 - MathF.Exp( -(back ? Recentre : WindOn) * dt ));
		if ( steer == 0 && MathF.Abs( Wheel ) < .004f ) Wheel = 0;
	}

	void Spring( float dt )
	{
		const float k = 15;
		lagSpeed += (-k * k * lag.z - 2 * k * lagSpeed) * dt;
		lag = (lag * MathF.Exp( -k * dt )).WithZ( Math.Clamp( lag.z + lagSpeed * dt, -9, 26 ) );
		float rate = Airborne ? 40 : 13 + Velocity.Length * .01f;
		soft = Vector3.Lerp( soft, Rotation.Up, 1 - MathF.Exp( -rate * dt ) ).Normal;
	}

	void Remember( float dt )
	{
		// Keep a pose from at least half a second before leaving the road, not the very edge.
		if ( Airborne || tip > 0 || Normal.z < .8f || !centred || !(on[0] && on[1] && on[2] && on[3]) ) return;
		if ( (safeAge += dt) < .5f ) return;
		safeAge = 0;
		SafePosition = nextSafe;
		SafeYaw = nextYaw;
		nextSafe = Position;
		nextYaw = Yaw;
	}

	bool Pad( Vector3 from, Vector3 to, float dt )
	{
		if ( Course == null ) return false;
		var up = Rotation.Up * Half.z;
		var v = Velocity;
		if ( !latch.Step( Course, from + up, to + up, Rotation, Half, dt, ref v, out var kind ) ) return false;
		Velocity = v;
		slick = .45f;
		Fired?.Invoke( kind );
		return Pads.Launches( kind );
	}

	// ---- On the road ----

	void Drive( float dt )
	{
		var n = Normal;
		var v = Velocity + (Vector3.Down * Gravity + n * (Gravity * n.z)) * dt;
		var forward = Along( Rotation.FromYaw( Yaw ).Forward, n );
		float along = Vector3.Dot( v, forward );
		bool idle = throttle == 0 || brake || parked;
		if ( tip <= 0 && idle && v.Length < 14 && (n.z > .82f || brake || parked) )
		{
			Velocity = Vector3.Zero;
			return;
		}

		// The turn follows the wheels, so it reverses by itself when backing up and stops when the car does.
		float rate = Wheel * along / (TightRadius + along * along / SpeedRadius);
		if ( brake && MathF.Abs( along ) > 120 ) rate *= 1.35f;
		Yaw = Turn( Yaw + rate * dt * 180 / MathF.PI );
		forward = Along( Rotation.FromYaw( Yaw ).Forward, n );
		var left = Vector3.Cross( n, forward ).Normal;
		along = Vector3.Dot( v, forward );
		float side = Vector3.Dot( v, left );

		// The slide dies away over a moment. Most of the speed it held comes back as forward speed.
		float fast = Math.Clamp( v.Length / TopSpeed, 0, 1 );
		float grip = slick > 0 ? 1.2f : brake ? HandBrakeGrip : Grip + (FastGrip - Grip) * fast;
		float kept = side * MathF.Exp( -grip * dt );
		if ( MathF.Abs( along ) > MathF.Abs( side ) )
			along = MathF.Sign( along ) * MathF.Sqrt( along * along + (side * side - kept * kept) * .85f );
		side = kept;

		float Toward( float value, float goal, float change ) => value < goal ? MathF.Min( goal, value + change ) : MathF.Max( goal, value - change );
		if ( brake ) along = Toward( along, 0, HandBrake * dt );
		if ( parked ) along = Toward( along, 0, ParkingBrake * dt );
		else if ( throttle == 0 ) along = Toward( along, 0, Coast * dt );
		else if ( throttle * along < -5 ) along = Toward( along, 0, Brake * MathF.Abs( throttle ) * dt );
		else if ( !brake )
		{
			float top = throttle > 0 ? TopSpeed : ReverseSpeed, pull = throttle > 0 ? Engine : ReverseEngine;
			float share = MathF.Abs( along ) / top;
			if ( share < 1 ) along += throttle * pull * (1 - share * share * share) * dt;
		}
		float over = MathF.Abs( along ) - TopSpeed;
		if ( over > 0 ) along = MathF.Sign( along ) * (TopSpeed + MathF.Max( 0, over - (OverDrag + over * OverDragRate) * dt ));
		Velocity = forward * along + left * side;
	}

	static float Turn( float yaw ) => yaw > 180 ? yaw - 360 : yaw < -180 ? yaw + 360 : yaw;

	void RoadStep( float dt )
	{
		float oldYaw = Yaw;
		Drive( dt );
		lift = MathF.Max( 0, lift - Gravity * dt );
		var next = Position + Velocity * dt;
		if ( Pad( Position, next, dt ) )
		{
			Leave();
			AirStep( dt );
			return;
		}
		Look( next, 40 );
		centred = centred && middle.Height >= next.z - rise - Lip;
		int mask = 0;
		var touch = Vector3.Zero;
		var lean = Vector3.Zero;
		float level = 0;
		int count = 0;
		for ( int i = 0; i < 4; i++ )
		{
			on[i] = on[i] && ground[i] >= MathF.Min( plane[i], next.z - rise ) - Lip;
			if ( !on[i] ) continue;
			mask |= 1 << i;
			touch += offset[i];
			lean += normals[i];
			level += ground[i];
			count++;
		}

		Vector3 n;
		float z;
		if ( centred )
		{
			n = middle.Normal;
			z = middle.Height;
			tip = 0;
		}
		else if ( Holds( mask ) )
		{
			n = lean.Normal;
			z = level / count;
			tip = 0;
		}
		else if ( count == 0 )
		{
			Leave();
			AirStep( dt );
			return;
		}
		else
		{
			var out_ = -(touch / count).WithZ( 0 ).Normal;
			float speed = Vector3.Dot( Velocity, out_ );
			if ( speed > 220 )
			{
				Leave();
				AirStep( dt );
				return;
			}
			if ( speed < -60 )
			{
				// The nose is on a ledge and the car is still moving on to it.
				n = lean.Normal;
				z = level / count;
				tip = 0;
			}
			else
			{
				// Too slow to fly off. Roll over the edge instead of hanging on it.
				var edge = Edge( next, touch / count );
				tip = MathF.Min( 38, tip + 130 * dt );
				float angle = tip * MathF.PI / 180;
				n = Vector3.Up * MathF.Cos( angle ) + out_ * MathF.Sin( angle );
				z = edge.z - MathF.Tan( angle ) * Vector3.Dot( (next - edge).WithZ( 0 ), out_ );
				if ( speed < 80 ) Velocity += out_ * (80 - speed);
			}
		}

		float away = Vector3.Dot( Velocity, n );
		if ( away > 0 && tip <= 0 && (lift += away) > Stick )
		{
			Leave();
			AirStep( dt );
			return;
		}
		// Joins and slopes redirect the speed. They never eat it.
		float pace = Velocity.Length;
		var along = Onto( Velocity, n );
		if ( along.LengthSquared > 1e-4f ) Velocity = along.Normal * pace;
		Normal = n;
		Settle( next, n, z, oldYaw );
	}

	void Leave()
	{
		Airborne = true;
		AirTime = lift = tip = rise = 0;
	}

	/// <summary>Opposite corners, or front and back on both sides, hold the middle up.</summary>
	static bool Holds( int mask ) => (mask & 9) == 9 || (mask & 6) == 6;

	/// <summary>Sample the road at the middle and under the four tyres. Order: front left, front right, back left, back right.</summary>
	void Look( Vector3 at, float reach )
	{
		var flat = Rotation.FromYaw( Yaw );
		var up = Rotation.Up;
		float x = WheelX * Rotation.Forward.WithZ( 0 ).Length, y = WheelY * Rotation.Left.WithZ( 0 ).Length;
		centred = Road.Probe( at + Vector3.Up * (Lip + 1), Lip + 1 + reach, out middle ) && middle.Normal.z >= Steepest;
		for ( int i = 0; i < 4; i++ )
		{
			var o = flat * new Vector3( i < 2 ? x : -x, i % 2 == 0 ? y : -y, 0 );
			offset[i] = o;
			plane[i] = at.z - (o.x * up.x + o.y * up.y) / up.z;
			on[i] = Road.Probe( (at + o).WithZ( plane[i] + Lip + 1 ), Lip + 1 + reach, out var hit ) && hit.Normal.z >= Steepest;
			ground[i] = hit.Height;
			normals[i] = hit.Normal;
		}
	}

	/// <summary>Where the ledge ends between a tyre on it and the middle, which is past it.</summary>
	Vector3 Edge( Vector3 at, Vector3 touch )
	{
		float a = 1, b = 0, z = at.z;
		for ( int i = 0; i < 5; i++ )
		{
			float t = (a + b) / 2;
			var p = at + touch * t;
			if ( Road.Probe( p + Vector3.Up * 34, 34 + Lip, out var hit ) ) { a = t; z = hit.Height; }
			else b = t;
		}
		return (at + touch * a).WithZ( z );
	}

	/// <summary>Fit the car to the road plane at this point and check that the cabin has room there.</summary>
	void Settle( Vector3 next, Vector3 n, float z, float oldYaw )
	{
		var up = n;
		float raised = 0;
		if ( tip <= 0 )
		{
			// At speed a wheel hangs in the air for a moment instead of dropping off an edge.
			float droop = 30 + (3 - 30) * Math.Clamp( (Velocity.Length - 150) / 350, 0, 1 );
			Span<float> h = stackalloc float[4];
			for ( int i = 0; i < 4; i++ )
			{
				float guess = z - (offset[i].x * n.x + offset[i].y * n.y) / n.z;
				h[i] = on[i] ? Math.Clamp( ground[i], guess - droop, guess + 46 ) : guess;
			}
			float x = offset[0].WithZ( 0 ).LengthSquared, half = (offset[0] - offset[1]).Length / 2;
			x = MathF.Sqrt( MathF.Max( 1, x - half * half ) );
			var flat = Rotation.FromYaw( Yaw );
			float grade = Math.Clamp( (h[0] + h[1] - h[2] - h[3]) / (4 * x), -1.5f, 1.5f );
			float bank = Math.Clamp( (h[0] + h[2] - h[1] - h[3]) / (4 * half), -1.5f, 1.5f );
			up = (Vector3.Up - flat.Forward * grade - flat.Left * bank).Normal;
			raised = Math.Clamp( (h[0] + h[1] + h[2] + h[3]) / 4 - z, 0, 24 );
		}
		var to = next.WithZ( z + raised );
		var pose = Pose( Yaw, up );
		if ( Clear( Position, Rotation, to, pose, out var wall ) )
		{
			Move( to, pose, next );
			rise = raised;
			Trapped = 0;
			return;
		}
		if ( wall.Inside )
		{
			// Turning or tilting put a corner into something. Slide out sideways if there is room.
			if ( Lift( to, pose, out var free ) || Nudge( to, pose, out free ) )
			{
				Move( free, pose, next );
				rise = raised + free.z - to.z;
				return;
			}
			Yaw = oldYaw;
			if ( Clear( Position, Rotation, to, Rotation, out wall ) )
			{
				Move( to, Rotation, next );
				rise = raised;
				return;
			}
			if ( Duck( next ) ) return;
			if ( wall.Inside )
			{
				Velocity *= .5f;
				Trapped += LongestStep;
				Escape();
				return;
			}
		}
		else if ( wall.Normal.z > .2f )
		{
			// The old pose brushed the road or a drivable edge on the way. Only the new pose matters.
			var free = to;
			if ( Fits( to, pose ) || wall.Normal.z > Steepest && Nudge( to, pose, out free ) || Lift( to, pose, out free ) )
			{
				Move( free, pose, next );
				rise = raised + free.z - to.z;
				return;
			}
		}
		else if ( wall.Normal.z < -.3f && Duck( next ) ) return;
		Strike( to, wall, oldYaw );
	}

	/// <summary>Under a low roof the tyres may want to climb with no room above. Keep level so it can still back out.</summary>
	bool Duck( Vector3 next )
	{
		var low = next.WithZ( MathF.Min( next.z, Position.z ) );
		if ( !Clear( Position, Rotation, low, Rotation, out _ ) ) return false;
		Move( low, Rotation, next );
		return true;
	}

	void Move( Vector3 to, Rotation pose, Vector3 expected )
	{
		// The drawn body eases over whatever the wheels just stepped up or down.
		lag += expected - to;
		lag = lag.WithZ( 0 ).ClampLength( 14 ).WithZ( Math.Clamp( lag.z, -9, 26 ) );
		Position = to;
		Rotation = pose;
	}

	bool Clear( Vector3 from, Rotation old, Vector3 to, Rotation pose, out WallHit wall )
	{
		var a = from + old.Up * CabinMiddle;
		var b = to + pose.Up * CabinMiddle;
		if ( Road.Sweep( a, b, old, Cabin, out wall ) ) return false;
		if ( old == pose && (b - a).LengthSquared > 1e-6f ) return true;
		return !Road.Sweep( b, b + Vector3.Up * .05f, pose, Cabin, out wall ) || !wall.Inside;
	}

	public bool Fits( Vector3 at, Rotation pose ) =>
		!Road.Sweep( at + pose.Up * CabinMiddle, at + pose.Up * CabinMiddle + Vector3.Up * .05f, pose, Cabin, out var hit ) || !hit.Inside;

	/// <summary>The corners of the cabin reach further than the tyres. At the foot of a steep bank they need a little more room.
	/// Never enough to get over a 25 inch step.</summary>
	bool Lift( Vector3 at, Rotation pose, out Vector3 free )
	{
		foreach ( float up in stackalloc float[] { 3, 6, 10 } )
			if ( Fits( free = at + Vector3.Up * up, pose ) ) return true;
		free = at;
		return false;
	}

	bool Nudge( Vector3 at, Rotation pose, out Vector3 free )
	{
		foreach ( float push in stackalloc float[] { .6f, 1.5f, 3, 6, 12 } )
			for ( int i = 0; i < 8; i++ )
			{
				free = at + Rotation.FromYaw( Yaw + 90 + i * 45 ).Forward * push;
				if ( Fits( free, pose ) ) return true;
			}
		free = at;
		return false;
	}

	/// <summary>Something closed in on the car. Look a little further out each moment, sideways first and then up.</summary>
	void Escape()
	{
		float reach = MathF.Min( 130, 2 + Trapped * 80 );
		for ( int i = 0; i < 9; i++ )
		{
			var free = Position + (i < 8 ? Rotation.FromYaw( Yaw + 180 + i * 45 ).Forward : Vector3.Up) * reach;
			if ( !Fits( free, Rotation ) || Road.Sweep( free + Vector3.Up * CabinMiddle, Position + Vector3.Up * CabinMiddle, Rotation, new Vector3( 1 ), out _ ) ) continue;
			Move( free, Rotation, Position );
			Airborne = true;
			return;
		}
	}

	/// <summary>Slide along a wall. A head-on hit gives a small bounce back.</summary>
	void Strike( Vector3 to, WallHit wall, float oldYaw )
	{
		var flat = Velocity.WithZ( 0 );
		var w = wall.Normal.WithZ( 0 );
		w = w.LengthSquared > .02f ? w.Normal : flat.LengthSquared > 1 ? -flat.Normal : -Rotation.Forward.WithZ( 0 ).Normal;
		float speed = MathF.Max( 1, Velocity.Length ), into = MathF.Min( 0, Vector3.Dot( Velocity, w ) ), square = -into / speed;
		float bounce = square > .75f && speed > 120 ? MathF.Min( .2f, 130 / speed ) : 0;
		Velocity = Onto( Velocity - w * (into * (1 + bounce)), Normal ) * (1 - .12f * square * square);
		var move = to - Position;
		float length = MathF.Max( .001f, move.Length );
		var at = Position + move * MathF.Max( 0, wall.Fraction - .1f / length );
		if ( Fits( at + w * .3f, Rotation ) ) at += w * .3f;
		else if ( !Fits( at, Rotation ) ) at = Position;
		Position = at;

		// A glancing hit turns the nose along the wall, so the car keeps rolling instead of grinding.
		var nose = Rotation.FromYaw( Yaw ).Forward;
		float facing = Vector3.Dot( nose, w );
		if ( facing < -.03f && facing > -.8f && Forward > 0 )
		{
			float side = MathF.Sign( nose.x * w.y - nose.y * w.x );
			Yaw = Turn( Yaw + side * MathF.Min( 200 * LongestStep, MathF.Asin( -facing ) * 180 / MathF.PI ) * Math.Clamp( speed / 200, 0, 1 ) );
		}
		var turned = Pose( Yaw, Rotation.Up );
		if ( Fits( Position, turned ) ) Rotation = turned;
		else Yaw = oldYaw;
		if ( square > .5f && speed > 150 ) lagSpeed += 25;
	}

	// ---- In the air ----

	void AirStep( float dt )
	{
		AirTime += dt;
		safeAge = 0;
		float oldYaw = Yaw;
		Yaw = Turn( Yaw + Wheel * AirYaw * dt );
		var flat = Rotation.FromYaw( Yaw );
		var push = flat.Left * (Wheel * AirPush);
		if ( Vector3.Dot( Velocity, flat.Forward ) * throttle < TopSpeed ) push += flat.Forward * (throttle * 50);
		Velocity += push * dt;
		var next = Position + Velocity * dt + Vector3.Down * (Gravity * dt * dt / 2);
		Velocity += Vector3.Down * (Gravity * dt);
		Pad( Position, next, dt );

		// Lean gently into the arc and level the roll, so every landing starts from a driveable pose.
		float ahead = Vector3.Dot( Velocity, flat.Forward );
		float pitch = Math.Clamp( MathF.Atan2( Velocity.z, MathF.Max( 200, MathF.Abs( ahead ) ) ) * .6f, -.55f, .5f ) * (ahead < 0 ? -1 : 1);
		var goal = Vector3.Up * MathF.Cos( pitch ) - flat.Forward * MathF.Sin( pitch );
		var up = Vector3.Lerp( Rotation.Up, goal, 1 - MathF.Exp( -1.8f * dt ) ).Normal;
		var pose = Pose( Yaw, up );
		bool belly = false;
		if ( !Clear( Position, Rotation, next, pose, out var wall ) )
		{
			if ( wall.Inside )
			{
				if ( Nudge( next, pose, out var free ) ) next = free;
				else
				{
					Yaw = oldYaw;
					pose = Rotation;
					if ( !Clear( Position, Rotation, next, pose, out wall ) ) Bump( wall, ref next, ref belly, dt );
				}
			}
			else
			{
				pose = Rotation;
				Yaw = oldYaw;
				Bump( wall, ref next, ref belly, dt );
			}
		}
		bool still = (next - Position).Length < 8 * dt;
		Trapped = still ? Trapped + dt : 0;
		Position = next;
		Rotation = pose;
		if ( still && (Trapped > .6f || !Fits( Position, Rotation )) ) Escape();
		Touch( belly, oldYaw );
	}

	void Bump( WallHit wall, ref Vector3 next, ref bool belly, float dt )
	{
		var n = wall.Inside ? Vector3.Up : wall.Normal;
		if ( n.LengthSquared < .5f ) n = -Velocity.Normal;
		float into = MathF.Min( 0, Vector3.Dot( Velocity, n ) ), speed = MathF.Max( 1, Velocity.Length );
		float bounce = MathF.Abs( n.z ) < .3f && -into / speed > .75f ? MathF.Min( .2f, 130 / speed ) : 0;
		Velocity -= n * (into * (1 + bounce));
		var move = next - Position;
		next = Position + move * MathF.Max( 0, wall.Fraction - .1f / MathF.Max( .001f, move.Length ) );
		if ( Fits( next + n * .3f, Rotation ) ) next += n * .3f;
		else if ( !Fits( next, Rotation ) ) next = Position;
		if ( n.z <= Steepest ) return;
		// Resting on something the tyres cannot reach. Slip off it.
		belly = true;
		var flat = Velocity.WithZ( 0 );
		if ( flat.Length < 90 ) Velocity = (flat.Length > 30 ? flat.Normal : Rotation.Forward.WithZ( 0 ).Normal) * 90 + Vector3.Up * Velocity.z;
	}

	void Touch( bool belly, float oldYaw )
	{
		Look( Position, 62 );
		bool contact = belly || centred && middle.Height >= Position.z - .05f;
		int mask = 0, count = 0;
		var touch = Vector3.Zero;
		var lean = Vector3.Zero;
		float level = 0;
		for ( int i = 0; i < 4; i++ )
		{
			if ( !on[i] ) continue;
			if ( ground[i] >= plane[i] - .05f && Vector3.Dot( Velocity, normals[i] ) < -5 ) contact = true;
			if ( ground[i] < plane[i] - Lip ) continue;
			mask |= 1 << i;
			touch += offset[i];
			lean += normals[i];
			level += ground[i];
			count++;
		}
		if ( !contact ) return;
		static float Slope( Vector3 v ) => MathF.Sqrt( MathF.Max( 0, 1 - v.z * v.z ) ) / MathF.Max( .2f, v.z );
		Vector3 n;
		float z;
		if ( centred && middle.Height >= Position.z - Lip - WheelX * (Slope( middle.Normal ) + Slope( Rotation.Up )) )
		{
			n = middle.Normal;
			z = middle.Height;
		}
		else if ( count > 0 )
		{
			if ( !Holds( mask ) && Vector3.Dot( Velocity, -(touch / count).WithZ( 0 ).Normal ) > 220 ) return;
			n = lean.Normal;
			z = level / count;
		}
		else return;
		float fall = -Vector3.Dot( Velocity, n );
		if ( fall <= 0 ) return;

		// Fall speed turns into speed along a slope. Uphill landings keep nearly all of the forward speed.
		float flat = Velocity.WithZ( 0 ).Length;
		var along = Onto( Velocity, n );
		if ( along.WithZ( 0 ).Length < flat * .94f && Vector3.Dot( along.WithZ( 0 ), Velocity.WithZ( 0 ) ) > 0 && along.LengthSquared > 1 )
			along = along.Normal * MathF.Max( along.Length, flat * .94f );
		Velocity = along;
		Airborne = false;
		Normal = n;
		lift = tip = 0;
		Trapped = 0;
		Landed?.Invoke( fall );
		Settle( Position, n, z, oldYaw );
		lagSpeed -= MathF.Min( 170, fall * .3f );
	}
}
