namespace Overshoot;

internal enum RadioFormat { Unsupported, Mp3, Ogg, Wave, Flac, Aiff }

internal static class RadioLimits
{
	const int MiB = 1024 * 1024;
	const int LosslessMiB = 96, CompressedMiB = 32;
	const int LowestRate = 8000, HighestRate = 192000;

	// Decoding holds 96 MiB of stereo PCM16 plus a mono copy of up to 48 MiB: 8 minutes 44 seconds at 48 kHz.
	internal const int FrameLimit = 24 * MiB;

	internal static bool Listed( string name ) => FormatOf( name ) != RadioFormat.Unsupported;

	internal static RadioFormat FormatOf( string path ) => Extension( path ) switch
	{
		"mp3" => RadioFormat.Mp3,
		"ogg" or "oga" or "opus" => RadioFormat.Ogg,
		"wav" or "wave" => RadioFormat.Wave,
		"flac" => RadioFormat.Flac,
		"aif" or "aiff" or "aifc" => RadioFormat.Aiff,
		_ => RadioFormat.Unsupported
	};

	static string Extension( string path )
	{
		int dot = path.LastIndexOf( '.' );
		return dot < 0 ? "" : path[(dot + 1)..].ToLowerInvariant();
	}

	internal static bool IsPlayableRate( double rate ) => rate is >= LowestRate and <= HighestRate;

	internal static string SizeProblem( RadioFormat format, long bytes )
	{
		if ( bytes <= 0 ) return "File missing or empty. Refresh the list.";
		bool lossless = format is RadioFormat.Wave or RadioFormat.Flac or RadioFormat.Aiff;
		int limitMiB = lossless ? LosslessMiB : CompressedMiB;
		return bytes <= (long)limitMiB * MiB ? null : $"File too large. Limit for this format is {limitMiB} MiB.";
	}
}
