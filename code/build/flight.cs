namespace Overshoot;

/// <summary>The way through the air from a pad, for someone who runs onto it.</summary>
public static class Flight
{
	const float Step = .05f, Longest = 8;

	/// <summary>A rebound plate depends too much on how you hit it.</summary>
	public static bool Shows( PieceKind kind ) => Pads.Launches( kind ) && kind != PieceKind.Rebound;

	/// <summary>A pad that throws any way is entered along <paramref name="ahead"/>. The others are entered along their arrow.</summary>
	public static List<Vector3> From( Course course, Piece pad, Vector3 ahead )
	{
		var up = pad.Rotation.Up;
		var way = pad.Kind == PieceKind.LaunchPadAnyWay ? ahead : pad.Rotation.Forward;
		var velocity = Pads.Velocity( pad, (way - up * Vector3.Dot( way, up )).Normal * Ride.Run );
		var at = pad.Position + up * pad.Info.Size.z;
		var path = new List<Vector3> { at };
		for ( float time = 0; time < Longest; time += Step )
		{
			var next = at + velocity * Step + Vector3.Down * (Ride.Gravity * Step * Step / 2);
			velocity += Vector3.Down * (Ride.Gravity * Step);
			var leg = next - at;
			var hit = Aiming.Cast( course, at, leg, leg.Length, p => p.Info.Structure && p.Id != pad.Mount );
			path.Add( hit.Hit ? hit.Point : next );
			if ( hit.Hit || next.z < course.Preset.KillZ ) break;
			at = next;
		}
		return path;
	}
}
