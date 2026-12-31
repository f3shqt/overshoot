using System.IO;

namespace Overshoot;

public sealed record WorldFile
{
	public enum Health { Missing, Good, Damaged, Newer }

	const uint MagicOvrs = 0x5352564F;
	const ushort FormatVersion = 1;
	const int ChecksumBytes = sizeof( ulong );
	const int MinBytes = 16;
	const string FallbackName = "World";
	public const int MaxNameLength = 32;
	public const int MaxBytes = Blob.MaxPackedBytes + 1024;

	public int Generation { get; init; }
	public string Name { get; init; } = "";
	public string Preset { get; init; } = "";
	public long CreatedTicks { get; init; }
	public long SavedTicks { get; init; }
	public int PieceCount { get; init; }
	public byte[] EncodedCourse { get; init; } = Array.Empty<byte>();

	bool IsPlausible =>
		Generation >= 1
		&& Preset.Length is >= 1 and <= CourseState.MaxPresetKeyLength
		&& IsDate( CreatedTicks ) && IsDate( SavedTicks )
		&& PieceCount is >= 0 and <= Course.MaxPieces;

	static bool IsDate( long ticks ) => ticks >= 0 && ticks <= DateTime.MaxValue.Ticks;

	public byte[] Encode()
	{
		using var stream = new MemoryStream();
		using var writer = new BinaryWriter( stream );
		writer.Write( MagicOvrs );
		writer.Write( FormatVersion );
		writer.Write( Generation );
		writer.Write( CreatedTicks );
		writer.Write( SavedTicks );
		writer.Write( CleanName( Name ) );
		writer.Write( Preset );
		writer.Write( PieceCount );
		writer.Write( EncodedCourse.Length );
		writer.Write( EncodedCourse );
		writer.Flush();
		writer.Write( Blob.Checksum( stream.ToArray() ) );
		writer.Flush();
		return stream.ToArray();
	}

	public static (Health Health, WorldFile File) Read( byte[] data )
	{
		if ( data == null ) return (Health.Missing, null);
		if ( data.Length is < MinBytes or > MaxBytes ) return (Health.Damaged, null);
		try
		{
			using var reader = new BinaryReader( new MemoryStream( data ) );
			if ( reader.ReadUInt32() != MagicOvrs || !HasValidChecksum( data ) ) return (Health.Damaged, null);
			int version = reader.ReadUInt16();
			if ( version > FormatVersion ) return (Health.Newer, null);
			if ( version != FormatVersion ) return (Health.Damaged, null);
			var file = ReadContents( reader, data.Length );
			bool reachedChecksum = reader.BaseStream.Position == data.Length - ChecksumBytes;
			bool good = reachedChecksum && file.IsPlausible && CourseState.DecodeOrNull( file.EncodedCourse )?.Preset == file.Preset;
			return good ? (Health.Good, file) : (Health.Damaged, null);
		}
		catch ( Exception ) { return (Health.Damaged, null); }
	}

	static bool HasValidChecksum( byte[] data )
	{
		int checksumStart = data.Length - ChecksumBytes;
		return Blob.Checksum( data.AsSpan( 0, checksumStart ) ) == BitConverter.ToUInt64( data, checksumStart );
	}

	static WorldFile ReadContents( BinaryReader reader, int fileBytes ) => new()
	{
		Generation = reader.ReadInt32(),
		CreatedTicks = reader.ReadInt64(),
		SavedTicks = reader.ReadInt64(),
		Name = CleanName( reader.ReadString() ),
		Preset = reader.ReadString(),
		PieceCount = reader.ReadInt32(),
		EncodedCourse = reader.ReadBytes( Math.Clamp( reader.ReadInt32(), 0, fileBytes ) )
	};

	public static string CleanName( string name )
	{
		var singleLine = new string( (name ?? "").Select( letter => IsPrintable( letter ) ? letter : ' ' ).ToArray() ).Trim();
		if ( singleLine.Length == 0 ) return FallbackName;
		return singleLine.Length > MaxNameLength ? singleLine[..MaxNameLength].Trim() : singleLine;
	}

	static bool IsPrintable( char letter ) => !char.IsControl( letter ) && !char.IsSurrogate( letter );
}
