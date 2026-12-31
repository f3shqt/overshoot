namespace Overshoot;

internal sealed class MalformedAudioException : Exception;

internal static class RadioBytes
{
	internal static bool HasTag( this ReadOnlySpan<byte> data, string tag )
	{
		if ( data.Length < tag.Length ) return false;
		for ( int i = 0; i < tag.Length; i++ )
			if ( data[i] != tag[i] ) return false;
		return true;
	}

	internal static byte TakeByte( ref ReadOnlySpan<byte> data )
	{
		if ( data.IsEmpty ) throw new MalformedAudioException();
		byte first = data[0];
		data = data[1..];
		return first;
	}
}
