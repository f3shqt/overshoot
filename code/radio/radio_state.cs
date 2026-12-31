namespace Overshoot;

internal enum RadioAction : byte { Pick, Play, Pause, Skip, ShuffleOn, ShuffleOff, Stop, Link, Unlink }

internal readonly record struct RadioRequest( RadioAction Action, int Cabinet, RadioTrack Track, bool Shuffle );

/// <summary>One group of linked cabinets. The epoch changes whenever frames have to start again, the take only
/// when a track starts from its beginning.</summary>
internal sealed record RadioGroup( int Id, int[] Cabinets, int Slot, int Revision, int Index, string Title,
	bool Paused, bool Shuffle, bool Multiple, int Epoch, int Take, string Note )
{
	internal const int SpeakerLimit = 32;

	internal RadioTrack Track => new( Slot, Revision, Index, Title );
	internal bool HasRoom => Cabinets.Length < SpeakerLimit;
	internal bool Has( int cabinet ) => Array.IndexOf( Cabinets, cabinet ) >= 0;
}

internal sealed record RadioShare( int Slot, int Revision );

internal sealed record RadioNote( int[] Cabinets, string Text );

internal sealed record RadioState( RadioShare[] Shares, RadioGroup[] Groups, RadioNote[] Notes )
{
	internal static readonly RadioState Empty = new( Array.Empty<RadioShare>(), Array.Empty<RadioGroup>(), Array.Empty<RadioNote>() );
}
