namespace Overshoot;

public enum PresenceSend { None, Motion, Final }

public sealed class PresencePace
{
	const double SecondsBetweenMotion = 1 / 12.0, SecondsUntilFinal = .3;

	byte[] lastSent = PresenceCodec.Encode( PresenceState.Nothing );
	double lastSentAt = double.MinValue;
	bool finalSent = true;

	public void RepeatFinal() => finalSent = false;

	public PresenceSend Next( byte[] state, double now )
	{
		bool unchanged = state.AsSpan().SequenceEqual( lastSent );
		if ( unchanged && finalSent ) return PresenceSend.None;
		if ( now - lastSentAt < (unchanged ? SecondsUntilFinal : SecondsBetweenMotion) ) return PresenceSend.None;
		lastSentAt = now;
		lastSent = state;
		finalSent = unchanged;
		return unchanged ? PresenceSend.Final : PresenceSend.Motion;
	}

	public static bool IsNewer( ushort sequence, ushort than ) => (short)(ushort)(sequence - than) > 0;
}
