namespace Overshoot;

/// <summary>What the ground part of a run remembers between physics steps.</summary>
public struct RideState
{
	/// <summary>Surface under the rider on the last grounded step.</summary>
	public Vector3 Normal;
	public bool Sliding;
	/// <summary>Seconds left without friction after a landing or a strip.</summary>
	public float Grace;
	/// <summary>Steepest recent uphill surface and how far the rider has gone since leaving it.</summary>
	public Vector3 Climb;
	public float SinceClimb;

	public static RideState Fresh => new() { Normal = Vector3.Up, Climb = Vector3.Up, SinceClimb = 1000 };
}

/// <summary>The velocity rules for a runner. No scene access, so every rule is checked offline.
/// The stock controller keeps only horizontal velocity while grounded. "Flat" below means that part, and
/// <see cref="Surface"/> gives the real velocity along the slope.</summary>
public static class Ride
{
	public const float Gravity = 800;
	/// <summary>Sprint speed. Above it the runner starts to coast, and coasts fully from Full.</summary>
	public const float Run = 320, Full = 450;
	public const float Grip = 4, Glide = .6f, SlideGrip = .25f, StopSpeed = 100, Acceleration = 10;
	/// <summary>Share of the glide friction that is left on a steep descent.</summary>
	public const float Downhill = .35f;
	public const float AirAcceleration = 100, AirCap = 30;
	/// <summary>A crouch above SlideStart slides until SlideEnd. Downhill it starts almost at once.</summary>
	public const float SlideStart = 200, SlideStartDownhill = 60, SlideEnd = 90;
	/// <summary>Sideways grip in inches per second squared, and the fastest turn in radians per second.</summary>
	public const float Carve = 1700, CarveRate = 4.5f, SlideCarve = .6f;
	public const float GraceShort = .1f, GraceLong = .25f;
	/// <summary>Slowest approach and slowest climb that leave the ground at a lip.</summary>
	public const float LiftSpeed = 400, LiftRise = 110;
	/// <summary>The body still rests on the lip this far after the slope ended.</summary>
	public const float LiftReach = 44;

	static float Ease( float x )
	{
		x = Math.Clamp( x, 0, 1 );
		return x * x * (3 - 2 * x);
	}

	/// <summary>0 at sprint speed, 1 when fully coasting.</summary>
	public static float Carry( float speed ) => Ease( (speed - Run * 1.02f) / (Full - Run * 1.02f) );

	/// <summary>Velocity along the surface that has this horizontal part.</summary>
	public static Vector3 Surface( Vector3 flat, Vector3 normal )
	{
		if ( normal.z < .1f ) return flat.WithZ( 0 );
		return flat.WithZ( -(normal.x * flat.x + normal.y * flat.y) / normal.z );
	}

	/// <summary>Height gained for each inch travelled. Negative going down.</summary>
	public static float Grade( Vector3 flat, Vector3 normal )
	{
		float speed = flat.WithZ( 0 ).Length;
		return speed < 1 ? 0 : Surface( flat, normal ).z / speed;
	}

	/// <summary>Drop only the part of the velocity that goes into the surface.</summary>
	public static Vector3 Clip( Vector3 v, Vector3 normal )
	{
		float into = Vector3.Dot( v, normal );
		return into < 0 ? v - normal * into : v;
	}

	/// <summary>Horizontal speed after touching down. On a downslope or bank the fall turns into speed.</summary>
	public static Vector3 Land( Vector3 impact, Vector3 normal ) => Clip( impact, normal ).WithZ( 0 );

	public static float LandGrace( float fall ) => GraceShort + (GraceLong - GraceShort) * Math.Clamp( fall / 800, 0, 1 );

	/// <summary>Keep the speed along the surface when its angle changes. The path bends and nothing is lost.</summary>
	public static Vector3 Follow( Vector3 flat, Vector3 before, Vector3 now, float weight )
	{
		if ( weight <= 0 || Vector3.Dot( before, now ) > .99999f ) return flat;
		var path = Surface( flat, before );
		var next = path - now * Vector3.Dot( path, now );
		float speed = path.Length, left = next.Length;
		// A corner sharper than sixty degrees is a wall, not a transition.
		if ( left < speed * .5f || left < 1 ) return flat;
		return Vector3.Lerp( flat, (next * (speed / left)).WithZ( 0 ), weight );
	}

	/// <summary>Gravity along the surface. Downhill adds speed, uphill takes it back.</summary>
	public static Vector3 Slope( Vector3 flat, Vector3 normal, float weight, float dt ) =>
		flat + new Vector3( normal.x, normal.y, 0 ) * (Gravity * normal.z * weight * dt);

	/// <summary>Turn a fast runner towards the keys without changing the speed.</summary>
	public static Vector3 Steer( Vector3 flat, Vector3 wish, float weight, float dt )
	{
		float speed = flat.Length;
		if ( weight <= 0 || speed < 1 || wish.LengthSquared < 100 ) return flat;
		float now = MathF.Atan2( flat.y, flat.x ), want = MathF.Atan2( wish.y, wish.x );
		float turn = MathF.IEEERemainder( want - now, MathF.Tau );
		// Beyond a right angle the keys mean brake, not turn.
		if ( MathF.Abs( turn ) > MathF.PI * .55f ) return flat;
		float most = MathF.Min( CarveRate, Carve / speed ) * weight * dt;
		float angle = now + Math.Clamp( turn, -most, most );
		return new Vector3( MathF.Cos( angle ), MathF.Sin( angle ), 0 ) * speed;
	}

	public static bool Against( Vector3 flat, Vector3 wish ) =>
		wish.LengthSquared > 100 && Vector3.Dot( flat, wish ) < -.25f * flat.Length * wish.Length;

	public static float Friction( Vector3 flat, Vector3 normal, Vector3 wish, bool sliding, float grace )
	{
		float speed = flat.Length;
		bool steering = wish.LengthSquared > 100;
		if ( Against( flat, wish ) ) return Grip;
		if ( grace > 0 && (steering || sliding) ) return 0;
		if ( sliding ) return SlideGrip;
		if ( !steering ) return Grip;
		float carry = Carry( speed );
		float down = Math.Clamp( -Grade( flat, normal ) / .5f, 0, 1 );
		return Grip + (Glide * (1 + (Downhill - 1) * down) - Grip) * carry;
	}

	static bool Slides( bool sliding, bool crouch, float speed, float grade )
	{
		if ( !crouch ) return false;
		return speed > (sliding ? SlideEnd : grade < -.1f ? SlideStartDownhill : SlideStart) || sliding && grade < -.1f;
	}

	/// <summary>Everything that shapes a grounded step before the stock controller runs its own friction and acceleration.</summary>
	public static Vector3 Ground( ref RideState state, Vector3 flat, Vector3 normal, Vector3 wish, bool crouch, float dt, out float friction )
	{
		flat = flat.WithZ( 0 );
		state.Sliding = Slides( state.Sliding, crouch, flat.Length, Grade( flat, normal ) );
		float weight = state.Sliding ? 1 : Carry( flat.Length );
		flat = Follow( flat, state.Normal, normal, weight );
		flat = Slope( flat, normal, weight, dt );
		flat = Steer( flat, wish, state.Sliding ? SlideCarve : weight, dt );
		state.Normal = normal;
		float grade = Grade( flat, normal );
		if ( grade > .08f )
		{
			state.Climb = normal;
			state.SinceClimb = 0;
		}
		else state.SinceClimb += flat.Length * dt;
		friction = Friction( flat, normal, wish, state.Sliding, state.Grace );
		state.Grace = MathF.Max( 0, state.Grace - dt );
		return flat;
	}

	/// <summary>The uphill the rider is on or has only just run off, otherwise straight up.</summary>
	public static Vector3 Lip( in RideState state ) => state.SinceClimb <= LiftReach ? state.Climb : Vector3.Up;

	/// <summary>True tangent velocity for leaving a lip at the present speed.</summary>
	public static Vector3 Launch( Vector3 flat, Vector3 normal, Vector3 climb ) => Surface( Follow( flat, normal, climb, 1 ), climb );

	/// <summary>Leave the ground when fast, climbing, and the ground ahead drops away. Heights are relative to the feet:
	/// near is one step in front of the leading edge, far is forty inches beyond it.</summary>
	public static bool Leaves( Vector3 launch, float near, float far, float dt ) =>
		launch.Length >= LiftSpeed && launch.z >= LiftRise && near < MathF.Max( 1, launch.z * dt * .5f ) && far < -6;

	/// <summary>Extra lift for a jump timed on a climb. Nothing at walking or sprinting speed.</summary>
	public static float JumpLift( Vector3 flat, Vector3 normal ) => MathF.Max( 0, Surface( flat, normal ).z ) * Carry( flat.Length );

	/// <summary>More speed went missing in one step than friction or steering can explain.</summary>
	public static bool Lost( Vector3 intent, Vector3 actual )
	{
		float wanted = intent.WithZ( 0 ).Length;
		return wanted > 120 && actual.WithZ( 0 ).Length < wanted * .975f - 3;
	}

	/// <summary>The stock controller's own grounded or airborne step: friction, then acceleration towards the keys.</summary>
	public static Vector3 Native( Vector3 v, Vector3 wish, bool grounded, float friction, float dt )
	{
		float want = wish.Length;
		var way = want > 0 ? wish / want : Vector3.Zero;
		if ( !grounded )
		{
			float room = MathF.Min( want, AirCap ) - Vector3.Dot( v, way );
			return room > 0 ? v + way * MathF.Min( AirAcceleration * want * dt, room ) : v;
		}
		v = v.WithZ( 0 );
		float speed = v.Length;
		if ( speed >= .1f ) v *= MathF.Max( 0, speed - MathF.Max( speed, StopSpeed ) * friction * dt ) / speed;
		float add = want - Vector3.Dot( v, way );
		return add > 0 ? v + way * MathF.Min( Acceleration * want * dt, add ) : v;
	}

	/// <summary>Holding a key across the direction of travel would add speed on low friction ground. Turning is free, speed is not.</summary>
	public static Vector3 Hold( Vector3 flat, float before )
	{
		float speed = flat.Length, most = MathF.Max( before, Run );
		return speed > most ? flat * (most / speed) : flat;
	}
}
