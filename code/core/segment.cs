namespace Overshoot;

internal readonly record struct Segment( Vector3 From, Vector3 To )
{
	const float MinLengthSquared = 1;

	public float DistanceTo( Vector3 point )
	{
		var span = To - From;
		float share = Math.Clamp( Vector3.Dot( point - From, span ) / MathF.Max( MinLengthSquared, span.LengthSquared ), 0, 1 );
		return (From + span * share - point).Length;
	}
}
