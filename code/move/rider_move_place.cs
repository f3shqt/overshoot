namespace Overshoot;

/// <summary>Run start, restart and keeping the player out of new builds and raised ground.</summary>
public sealed partial class RiderMove
{
	/// <summary>Falling this far under the sea counts as a fall.</summary>
	const float Sink = 40;
	const float Remembered = .25f;
	static readonly BBox Stand = new( new Vector3( -16, -16, 0 ), new Vector3( 16, 16, 72 ) );

	static readonly BBox Slim = new( new Vector3( -8, -8, 0 ), new Vector3( 8, 8, 72 ) );

	Course watched;
	/// <summary>Somewhere to come back to.</summary>
	readonly record struct Footing( Vector3 At, Angles Look );
	Footing? start, checkpoint, safe;
	bool above = true;
	TimeSince sinceSafe;
	RealTimeUntil settle;

	Course Course => Session.Current?.Course;

	/// <summary>Restart from here from now on.</summary>
	public void SetStart()
	{
		if ( IsProxy || !pc.IsValid() ) return;
		var at = WorldPosition;
		if ( !pc.IsOnGround && !Fits( at, 2, 300, out at ) )
		{
			Session.Current?.Notify( "Stand somewhere first" );
			return;
		}
		start = new( at, pc.EyeAngles );
		checkpoint = null;
		Clock.Reset();
		Session.Current?.Notify( "Run start set" );
	}

	/// <summary>Back to the last checkpoint with the time still running. Without one, back to the run start.</summary>
	public void Return()
	{
		if ( IsProxy || !pc.IsValid() || Course is not { } course ) return;
		if ( checkpoint == null ) Clock.Reset();
		if ( (checkpoint ?? start ?? safe) is Footing back && Near( back.At, out var at ) ) Put( at, back.Look, Vector3.Zero );
		else
		{
			var spawn = course.Preset.SpawnFor( rider.Slot );
			Put( Near( spawn, out at ) ? at : OnTop( spawn ), new Angles( 0, course.Preset.SpawnYaw, 0 ), Vector3.Zero );
		}
		Peak = idle = 0;
	}

	/// <summary>Give up this run and go back to its start.</summary>
	public void Restart()
	{
		checkpoint = null;
		Return();
	}

	/// <summary>Teleport with the feet at this point.</summary>
	public void Place( Vector3 feet, float yaw, Vector3 velocity = default ) => Put( feet, new Angles( 0, yaw, 0 ), velocity );

	void Put( Vector3 at, Angles look, Vector3 velocity )
	{
		if ( IsProxy || !pc.IsValid() ) return;
		pc.EyeAngles = look.WithRoll( 0 );
		Shift( at, velocity );
		if ( view.IsValid() ) view.Snap();
	}

	void Shift( Vector3 at, Vector3 velocity )
	{
		WorldPosition = at;
		Transform.ClearInterpolation();
		if ( pc.Body.IsValid() ) pc.Body.Velocity = velocity;
		pc.WishVelocity = Vector3.Zero;
		pc.PreventGrounding( 0 );
		pc.CoyoteTime = Coyote;
		thrown = false;
		feet = at;
		above = true;
		raced = null;
		Forget();
	}

	/// <summary>A standing player fits here with walkable ground below. Checks the records as well, because
	/// colliders for a new part can arrive a moment after the part itself.</summary>
	bool Fits( Vector3 at, float up, float down, out Vector3 spot ) => Fits( Stand, at, up, down, out spot );

	bool Fits( BBox shape, Vector3 at, float up, float down, out Vector3 spot )
	{
		spot = at;
		var hit = Probe( shape, at + Vector3.Up * up, at - Vector3.Up * down ).Run();
		if ( hit.StartedSolid || !hit.Hit || hit.Normal.z < .7f ) return false;
		spot = hit.EndPosition + Vector3.Up * .1f;
		return Open( spot, shape, .6f );
	}

	bool Open( Vector3 at, BBox shape, float skin )
	{
		var course = Course;
		if ( course == null ) return true;
		if ( at.z < course.Preset.KillZ + 20 || course.Preset.Water is float sea && at.z < sea - Sink * .5f ) return false;
		if ( course.Ground.Solid( at ) )
		{
			float under = course.Ground.HeightAt( at ) - at.z;
			if ( under is > 4 and < 400 ) return false;
		}
		return !Inside( course, at, shape, skin );
	}

	static bool Inside( Course course, Vector3 at, BBox shape, float skin )
	{
		var box = shape.Translate( at );
		foreach ( var piece in course.Near( box ) )
			if ( piece.Info.Blocks && Solids.Overlap( piece, box, skin ) ) return true;
		return false;
	}

	static readonly float[] Rises = { 2, 14, 40, 80, 140, 240 };
	static readonly float[] Rings = { 40, 80, 140, 220, 320 };

	/// <summary>This spot, or the closest free one around it.</summary>
	bool Near( Vector3 want, out Vector3 spot )
	{
		// The exact spot only has to fit the player. Anywhere else gets elbow room.
		foreach ( float up in Rises )
			if ( Fits( Slim, want, up, 24, out spot ) ) return true;
		if ( Fits( want, 2, 200, out spot ) ) return true;
		foreach ( float ring in Rings )
			for ( int i = 0; i < 8; i++ )
			{
				var at = want + Rotation.FromYaw( i * 45 ) * new Vector3( ring, 0, 0 );
				foreach ( float up in Rises )
					if ( Fits( at, up, 120, out spot ) && !OnPad( spot ) ) return true;
			}
		spot = want;
		return false;
	}

	/// <summary>Last resort: above everything that stands on this spot.</summary>
	Vector3 OnTop( Vector3 at )
	{
		var course = Course;
		float top = MathF.Max( at.z, course.Ground.Solid( at ) ? course.Ground.HeightAt( at ) : at.z );
		var column = new BBox( new Vector3( at.x - 16, at.y - 16, -20000 ), new Vector3( at.x + 16, at.y + 16, 20000 ) );
		foreach ( var piece in course.Near( column ).Where( p => !p.Info.Zone ) ) top = MathF.Max( top, course.BoundsOf( piece.Id ).Maxs.z );
		return at.WithZ( top + 2 );
	}

	bool OnPad( Vector3 at )
	{
		var course = Course;
		if ( course == null ) return false;
		var box = Stand.Translate( at );
		box = new BBox( box.Mins - 10, box.Maxs + 10 );
		return course.Near( box ).Any( p => p.Info.Pad );
	}

	/// <summary>Keep the newest footing a player could safely come back to.</summary>
	void Remember()
	{
		var course = Course;
		if ( course == null ) return;
		var at = WorldPosition;
		if ( settle ) above = !course.Ground.Solid( at ) || at.z > course.Ground.HeightAt( at ) - 8;
		if ( sinceSafe < Remembered || !pc.IsOnGround || groundTime < .3f || pc.GroundIsDynamic || pc.GroundNormal.z < .9f ) return;
		sinceSafe = 0;
		if ( OnPad( at ) || !Fits( at, 6, 8, out var spot ) ) return;
		// All four corners need ground, so the player never comes back to the very edge they fell from.
		for ( int i = 0; i < 4; i++ )
			if ( Drop( at + new Vector3( i < 2 ? 20 : -20, i % 2 == 0 ? 20 : -20, 0 ), 12, 14 ) is < -14 or > 12 ) return;
		safe = new( spot, pc.EyeAngles.WithPitch( 0 ) );
	}

	/// <summary>Falls and burials. True when the player was moved.</summary>
	bool Recover()
	{
		var course = Course;
		if ( course == null ) return false;
		var at = WorldPosition;
		bool fell = at.z < course.Preset.KillZ || course.Preset.Water is float sea && at.z < sea - Sink;
		if ( EntersResetZone( course ) || fell )
		{
			Return();
			return true;
		}
		return !settle && Unbury( course, at );
	}

	void Watch()
	{
		var course = Course;
		if ( course == watched ) return;
		if ( watched != null ) watched.Applied -= OnApplied;
		watched = course;
		// Another world: nothing remembered from the old one is valid.
		start = checkpoint = safe = null;
		Clock.Reset();
		Clock.ForgetRecords();
		above = true;
		Peak = 0;
		Forget();
		if ( course != null ) course.Applied += OnApplied;
	}

	void OnApplied( Change change )
	{
		// Colliders and terrain meshes may follow a few steps later, so keep checking for a moment.
		if ( change == null || change.Added.Length + change.Terrain.Length + change.Shown.Length > 0 ) settle = .5f;
		if ( change != null && change.Removed.Concat( change.Added ).Any( p => p.Info.Flag ) ) Clock.ForgetRecords();
	}

	/// <summary>Lift the player out of ground or parts that appeared around them.</summary>
	bool Unbury( Course course, Vector3 at )
	{
		var box = pc.BodyBox( 1, 1 );
		var speed = pc.Body.Velocity;
		if ( above && course.Ground.Solid( at ) )
		{
			float height = course.Ground.HeightAt( at );
			if ( at.z < height - .5f )
			{
				var top = at.WithZ( height + 1 );
				if ( !Inside( course, top, box, 1.5f ) )
				{
					Shift( top, speed.WithZ( MathF.Max( 0, speed.z ) ) );
					return true;
				}
				Shift( Near( top, out var free ) ? free : OnTop( top ), Vector3.Zero );
				return true;
			}
		}
		if ( !Inside( course, at, box, 2 ) ) return false;
		Shift( Near( at, out var spot ) ? spot : OnTop( at ), Vector3.Zero );
		return true;
	}
}
