namespace Overshoot;

/// <summary>Runs the driving model on the owner's machine and keeps the car out of trouble.</summary>
public sealed partial class Buggy : IRoad
{
	/// <summary>The same depth below the sea at which a swimmer is sent back.</summary>
	const float Sink = 40;
	readonly BuggyMotion motion = new();
	bool mine, above = true;
	float still, falls;
	TimeUntil settle, ready;
	TimeSince sinceRescue;

	/// <summary>Stand or drop the car somewhere at once. Owner only.</summary>
	void Place( Vector3 at, float yaw, bool snap = true )
	{
		motion.Road = this;
		motion.Fired = OnPad;
		motion.Landed = OnLanded;
		motion.Place( at, yaw );
		still = 0;
		settle = .6f;
		above = true;
		if ( !snap ) { ready = .3f; return; }
		Velocity = Vector3.Zero;
		Wheel = 0;
		WorldTransform = motion.Body;
		Transform.ClearInterpolation();
		framed = false;
		idle = 0;
		view.yaw = yaw;
	}

	protected override void OnFixedUpdate()
	{
		Watch();
		Seats();
		if ( IsProxy || course == null || Session.Current?.AtTitle != false ) { mine = false; return; }
		float dt = Time.Delta;
		if ( !mine )
		{
			// Carry on from wherever the last driver left it.
			mine = true;
			motion.Adopt( WorldTransform, Velocity, Wheel );
		}
		// Give the colliders of a fresh world or a new part a moment to arrive.
		if ( !ready || dt <= 0 ) return;
		if ( Rescue() ) return;
		if ( Driver < 0 && settle && still > .6f ) return;

		bool local = Driver >= 0 && Local.IsValid() && Local.Slot == Driver;
		bool control = local && Session.Current.Control && !BuildView.Overhead;
		var move = control ? Input.AnalogMove : Vector3.Zero;
		motion.Tick( move.x, move.y, control && Input.Down( "Jump" ), dt, Driver < 0 );
		still = motion.Airborne || motion.Velocity.LengthSquared > .1f ? 0 : still + dt;
		WorldTransform = motion.Body;
		Velocity = motion.Velocity;
		Wheel = motion.Wheel;
		Airborne = motion.Airborne;
	}

	/// <summary>Falls, burials and tight spots. True when the car was moved.</summary>
	bool Rescue()
	{
		var at = motion.Position;
		var ground = course.Ground;
		if ( at.z < course.Preset.KillZ || course.Preset.Water is float sea && at.z < sea - Sink )
		{
			// Falling again right after a rescue means that the spot is no good any more.
			falls = sinceRescue < 3 ? falls + 1 : 0;
			if ( Driver < 0 || falls > 0 ) Home();
			else Restart();
			sinceRescue = 0;
			return true;
		}
		if ( ground.Solid( at ) )
		{
			// Rising ground lifts the car. Under a floating island it may be below without having crossed the surface.
			float under = ground.HeightAt( at ) - at.z;
			if ( above && under > (settle ? 16 : 2) )
			{
				var top = at.WithZ( at.z + under + 1 );
				if ( Room( top, BuggyMotion.Pose( motion.Yaw, Vector3.Up ) ) )
				{
					var speed = motion.Velocity;
					motion.Place( top, motion.Yaw, speed.WithZ( MathF.Max( 0, speed.z ) ) );
					WorldTransform = motion.Body;
					still = 0;
				}
				else if ( !Unbury( top ) ) Home();
				return true;
			}
			above = under < 16;
		}
		else above = true;
		if ( !settle && Inside( at, motion.Rotation ) || motion.Trapped > 1.2f )
		{
			if ( !Unbury( motion.Trapped > 1.2f ? motion.SafePosition : at ) ) Home();
			return true;
		}
		return false;
	}

	/// <summary>The first free place above this one, or close beside it.</summary>
	bool Unbury( Vector3 at )
	{
		if ( !FindRoom( at, motion.Yaw, out var free ) ) return false;
		Place( free, motion.Yaw );
		return true;
	}

	bool FindRoom( Vector3 at, float yaw, out Vector3 free )
	{
		var pose = BuggyMotion.Pose( yaw, Vector3.Up );
		for ( int ring = 0; ring < 4; ring++ )
			for ( int i = 0; i < (ring == 0 ? 1 : 8); i++ )
				for ( int up = 0; up <= 160; up += up < 20 ? 5 : 20 )
				{
					free = at + Rotation.FromYaw( yaw + i * 45 ).Forward * (ring * 60) + Vector3.Up * up;
					if ( ring > 0 && course.Ground.Solid( free ) ) free.z = MathF.Max( free.z, course.Ground.HeightAt( free ) + 1 );
					// Beside the spot there has to be a floor as well.
					if ( Room( free, pose ) && (ring == 0 || ((IRoad)this).Probe( free + Vector3.Up * 10, 300, out _ )) ) return true;
				}
		free = at;
		return false;
	}

	bool Room( Vector3 at, Rotation pose ) =>
		(!above || !course.Ground.Solid( at ) || course.Ground.HeightAt( at ) < at.z + 12) && motion.Fits( at, pose ) && !Inside( at, pose );

	/// <summary>Judged from the records, because the collider of a new part can arrive a moment after the part.</summary>
	bool Inside( Vector3 at, Rotation pose )
	{
		var half = BuggyMotion.Cabin - new Vector3( 1.5f );
		var middle = at + pose.Up * BuggyMotion.CabinMiddle;
		var box = new Vector3[8];
		for ( int i = 0; i < 8; i++ )
			box[i] = middle + pose * new Vector3( (i & 1) == 0 ? half.x : -half.x, (i & 2) == 0 ? half.y : -half.y, (i & 4) == 0 ? half.z : -half.z );
		foreach ( var piece in course.Near( BBox.FromPoints( box ) ) )
		{
			if ( piece.Info.Pad || piece.Kind == PieceKind.Buggy ) continue;
			foreach ( var hull in piece.Info.Hulls )
				if ( Solids.Overlap( Solids.World( hull, piece.Pose ), box, 1 ) ) return true;
		}
		return false;
	}

	/// <summary>Back to where the part was placed.</summary>
	void Home()
	{
		if ( course.Find( PieceId ) is not { } piece ) return;
		float yaw = piece.Rotation.Yaw();
		above = true;
		FindRoom( piece.Position, yaw, out var free );
		Place( free, yaw );
	}

	/// <summary>The run start if the driver has one, otherwise the last safe spot on the road. The car comes along.</summary>
	void Restart()
	{
		var rider = Local;
		var at = motion.SafePosition;
		float yaw = motion.SafeYaw;
		if ( rider.IsValid() && rider.Slot == Driver && rider.Move?.HasStart == true )
		{
			// The rider knows the start and finds a free spot there. The seat picks them up again from it.
			rider.Move.Restart();
			at = rider.WorldPosition;
			yaw = rider.Controller.EyeAngles.yaw;
		}
		above = true;
		if ( FindRoom( at, yaw, out var free ) ) Place( free, yaw );
		else Home();
	}

	void OnApplied( Change change )
	{
		if ( IsProxy || change == null ) return;
		settle = .6f;
		still = 0;
		if ( mine ) motion.Loosen();
		// The part itself was moved or turned, so the car goes with it.
		if ( !change.Added.Any( p => p.Id == PieceId ) ) return;
		var old = change.Removed.FirstOrDefault( p => p.Id == PieceId );
		var now = change.Added.First( p => p.Id == PieceId );
		if ( old.Id == PieceId && old.Position == now.Position && old.Rotation == now.Rotation ) return;
		Home();
		ready = .1f;
	}

	void OnPad( PieceKind kind )
	{
		if ( Driver < 0 ) return;
		bool launch = Pads.Launches( kind );
		var sound = Sound.Play( launch ? "sounds/factory/switch.sound" : "sounds/factory/clamp.sound", WorldPosition );
		if ( !launch && sound.IsValid() ) sound.Volume *= .4f;
	}

	void OnLanded( float fall )
	{
		if ( Driver < 0 || fall < 260 ) return;
		var sound = Sound.Play( "sounds/factory/clamp.sound", WorldPosition );
		if ( !sound.IsValid() ) return;
		sound.Volume *= Math.Clamp( fall / 1600, .15f, .5f );
		sound.Pitch = .6f;
	}

	// ---- What the driving model sees. Riders on foot never stop a car.

	SceneTrace Clear( SceneTrace trace ) => trace.IgnoreGameObjectHierarchy( GameObject ).WithoutTags( "player", "trigger" );

	bool IRoad.Probe( Vector3 top, float depth, out RoadHit hit )
	{
		hit = default;
		bool found = false;
		var ground = course?.Ground;
		if ( ground != null && ground.Solid( top ) )
		{
			// The records are exact and always there, even while the terrain mesh is being rebuilt.
			float z = ground.Sample( top.x, top.y, out var n );
			if ( z <= top.z && z >= top.z - depth ) { hit = new( z, n ); found = true; }
		}
		var trace = Clear( Scene.Trace.Ray( top, top - Vector3.Up * depth ) ).WithoutTags( "buggy" ).Run();
		if ( trace.StartedSolid || !trace.Hit || found && trace.EndPosition.z <= hit.Height + .05f ) return found;
		hit = new( trace.EndPosition.z, trace.Normal );
		return true;
	}

	bool IRoad.Sweep( Vector3 from, Vector3 to, Rotation pose, Vector3 half, out WallHit hit )
	{
		var trace = Clear( Scene.Trace.Box( half * 2, from, to ).Rotated( pose ) ).Run();
		hit = new( trace.StartedSolid ? 0 : trace.Fraction, trace.Normal, trace.StartedSolid );
		return trace.Hit || trace.StartedSolid;
	}

	// ---- Riders on foot

	GameObject solid;
	Vector3 beforeHit;
	float pressed;
	bool close;

	/// <summary>Make the car a solid moving box for riders on foot. They can also stand on it. False when it already is one.</summary>
	public bool TryAddCollision()
	{
		if ( solid.IsValid() ) return false;
		solid = Kit.Child( GameObject, "Contact", Vector3.Zero, Rotation.Identity );
		void Box( Vector3 centre, Vector3 size )
		{
			var box = solid.AddComponent<BoxCollider>();
			box.Center = centre;
			box.Scale = size;
			box.Static = false;
		}
		Box( new( 0, 0, 19 ), new( 76, 44, 30 ) );
		Box( new( 1.5f, 0, 40.5f ), new( 4, 33, 13 ) );
		return true;
	}

	void IScenePhysicsEvents.PrePhysicsStep()
	{
		close = false;
		var rider = Local;
		if ( !rider.IsValid() || rider.IsProxy || SeatOf( rider ) >= 0 || !rider.Controller.IsValid() || !rider.Controller.Body.IsValid() ) return;
		float reach = 90 + Velocity.Length * Time.Delta;
		if ( (rider.WorldPosition - WorldPosition).LengthSquared > reach * reach ) { pressed = 0; return; }
		close = rider.Controller.Body.MotionEnabled;
		beforeHit = rider.Controller.Body.Velocity;
	}

	/// <summary>A fast car shoves the local rider, but never harder than a good jump.</summary>
	void IScenePhysicsEvents.PostPhysicsStep()
	{
		var rider = Local;
		if ( !close || !rider.IsValid() || rider.Vehicle.IsValid() ) return;
		var pc = rider.Controller;
		var now = pc.Body.Velocity;
		bool standing = pc.GroundObject.IsValid() && pc.GroundObject.Components.GetInAncestorsOrSelf<Buggy>() == this;
		if ( !standing && (now - beforeHit).Length > 80 )
		{
			now = now.ClampLength( MathF.Max( beforeHit.Length, 420 ) );
			pc.Body.Velocity = now.WithZ( MathF.Min( now.z, MathF.Max( beforeHit.z, 260 ) ) );
		}
		// Pinned inside, for example against a wall. Step out to a free side.
		var local = WorldTransform.PointToLocal( rider.WorldPosition );
		bool deep = MathF.Abs( local.x ) < 40 && MathF.Abs( local.y ) < 24 && local.z > -60 && local.z < 24;
		pressed = deep ? pressed + Time.Delta : 0;
		if ( pressed < .15f ) return;
		pressed = 0;
		rider.Move?.Place( ExitPoint(), pc.EyeAngles.yaw, beforeHit.ClampLength( 420 ) );
	}
}
