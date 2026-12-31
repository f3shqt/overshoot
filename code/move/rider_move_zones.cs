namespace Overshoot;

/// <summary>Reset zones: touching one counts as a fall.</summary>
public sealed partial class RiderMove
{
	bool inResetZone;

	/// <summary>True on the way in. A rider who comes back inside a zone can walk out of it again.</summary>
	bool EntersResetZone( Course course )
	{
		var body = pc.BodyBox( 1, 1 );
		bool arrived = raced == null, was = inResetZone;
		inResetZone = ResetZones.Touched( course, raced ?? WorldPosition, WorldPosition, body );
		return inResetZone && !was && !arrived;
	}
}
