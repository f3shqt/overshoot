namespace Overshoot;

/// <summary>Up and down in the overhead editor. While Shift is held with something in
/// hand, the mouse changes the height and the place on the map stays the same.</summary>
public sealed partial class Builder
{
	readonly record struct Lift( float MouseY, Vector3 Foot );

	Lift? lift;
	/// <summary>The part in hand was aimed here, or the carried parts were here, when the lift began.</summary>
	Aim liftedAim;
	Piece[] liftedParts;
	/// <summary>Where carried parts hang in the air. Null while they rest on something.</summary>
	float? carriedHeight;

	bool WantsLift => overhead && !dragCarry && Input.Down( "Run" );
	/// <summary>The mouse is being measured against the view, so the view has to keep still.</summary>
	public bool NeedsSteadyView => lift != null || dragging || HoldsHandle;
	/// <summary>The height of the working plane, or of the parts that are carried through the air.</summary>
	public float? BuildHeight => carriedHeight ?? WorkHeight;

	/// <summary>Over a gap between islands there is no ground to measure from.</summary>
	public float HeightAboveGround( Vector3 at ) => course.Ground.Solid( at ) ? at.z - course.Ground.HeightAt( at ) : at.z;

	void EndLift()
	{
		if ( lift == null ) return;
		lift = null;
		HandleLabel = "";
	}

	/// <summary>Whole layers, except that the starting height is always one of the choices.</summary>
	float LiftedHeight( Lift from )
	{
		float pulled = Handles.RiseOf( from.Foot, from.MouseY - Mouse.Position.y );
		float height = MathF.Abs( pulled ) < Placing.Layer / 2 ? from.Foot.z : MathF.Round( (from.Foot.z + pulled) / Placing.Layer ) * Placing.Layer;
		HandleLabel = $"Height  {HeightAboveGround( from.Foot.WithZ( height ) ):0}";
		return height;
	}

	/// <summary>Where the part in hand goes. The working plane follows it, so the next part goes on the same height.</summary>
	Aim LiftHand()
	{
		if ( lift == null ) liftedAim = lastAim;
		var from = lift ??= new( Mouse.Position.y, lastAim.Point );
		float height = LiftedHeight( from );
		if ( height == from.Foot.z )
		{
			WorkHeight = liftedAim.Air ? height : null;
			return liftedAim;
		}
		WorkHeight = WorkLevel.Above( WorkLevel.Floor( course, from.Foot ), height, course.Preset.Ceiling );
		if ( WorkHeight is float level ) return Aim.InAir( from.Foot.WithZ( level ), Eye.Position );
		float ground = course.Ground.Sample( from.Foot.x, from.Foot.y, out var normal );
		return Aim.OnGround( from.Foot.WithZ( ground ), normal, Eye.Position );
	}

	/// <summary>A lifted part is no longer right under the mouse, and a drag is measured from where the mouse is.</summary>
	Vector3 MouseAtHeight( float height )
	{
		var eye = Eye;
		float distance = (height - eye.Position.z) / eye.Forward.z;
		return eye.Position + eye.Forward * distance;
	}

	void LiftCarried()
	{
		if ( lift == null ) liftedParts = plan?.Pieces ?? carried;
		var from = lift ??= new( Mouse.Position.y, Editing.FootOf( liftedParts ) );
		float height = LiftedHeight( from );
		var placed = Editing.Shifted( liftedParts, Vector3.Up * (height - from.Foot.z) );
		planKey = default;
		if ( plan != null && !recheck && plan.Pieces.SequenceEqual( placed ) ) return;
		carriedHeight = HeightInAir( placed );
		PreviewCarried( placed );
	}

	float? HeightInAir( Piece[] parts ) => Editing.HangsInAir( course, parts ) ? Editing.FootOf( parts ).z : null;
}
