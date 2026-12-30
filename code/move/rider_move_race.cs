namespace Overshoot;

/// <summary>Flags: the clock, and where a rider comes back to.</summary>
public sealed partial class RiderMove
{
	const float HoldToRestart = .5f;
	/// <summary>Riders come back this far behind a flag, facing the way they went through it.</summary>
	const float RunUp = 40;

	readonly HashSet<int> touching = new();
	/// <summary>Feet at the last race step. Null after a teleport, which must not count as riding through a flag.</summary>
	Vector3? raced;
	TimeSince sinceReturn;

	public RunClock Clock { get; } = new();

	void Race( float dt )
	{
		if ( Course is not { } course ) return;
		var body = pc.BodyBox( 1, 1 ).Size;
		var feetNow = WorldPosition;
		var zones = course.FlagZones.Where( z => z.Touches( raced ?? feetNow, feetNow, body.x / 2, body.z ) ).ToArray();
		var entered = raced == null ? Array.Empty<FlagZone>() : zones.Where( z => !touching.Contains( z.Id ) ).ToArray();
		raced = feetNow;
		touching.Clear();
		touching.UnionWith( zones.Select( z => z.Id ) );

		Clock.Advance( dt );
		foreach ( var zone in entered.Where( z => z.Kind == PieceKind.CheckpointFlag ) ) PassCheckpoint( zone );
		foreach ( var zone in entered.Where( z => z.Kind == PieceKind.FinishFlag ) ) PassFinish( zone );
		var starts = zones.Where( z => z.Kind == PieceKind.StartFlag ).ToArray();
		if ( starts.Length == 0 ) Clock.Go();
		else StandAtStart( starts[0] );
	}

	void StandAtStart( FlagZone zone )
	{
		Clock.WaitAt( zone.Id );
		start = Behind( zone );
		checkpoint = null;
	}

	void PassCheckpoint( FlagZone zone )
	{
		bool taken = Clock.Reached.Contains( zone.Id );
		// Riding back through an old checkpoint must not undo progress in a timed run.
		if ( taken && Clock.Running ) return;
		Clock.Reach( zone.Id );
		checkpoint = Behind( zone );
		if ( !taken && !Clock.Running ) Session.Current?.Notify( "Checkpoint set" );
	}

	void PassFinish( FlagZone zone )
	{
		if ( !Clock.Running ) return;
		Clock.Finish( zone.Id );
		checkpoint = null;
		Sound.Play( "sounds/factory/switch.sound", WorldPosition );
	}

	Footing Behind( FlagZone zone )
	{
		var look = pc.EyeAngles.WithPitch( 0 );
		var behind = zone.Middle - Rotation.FromYaw( look.yaw ).Forward * RunUp;
		// The middle of a gate can hang over a gap. The flags themselves always stand on something.
		return new( Fits( behind, 40, 60, out var spot ) ? spot : zone.From, look );
	}
}
