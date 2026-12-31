using System.IO;

namespace Overshoot;

public readonly record struct GroundOffset( int Vertex, short Steps );

public sealed class CourseState
{
	public const int MaxPresetKeyLength = 32;
	public const int IdLimit = 1 << 30;
	const byte FormatVersion = 1;
	const int MaxPieces = 1 << 16, MaxGroundOffsets = 1 << 20, MaxHiddenScenery = 1 << 16;
	const int PieceBytes = 2 * sizeof( int ) + sizeof( byte ) + 7 * sizeof( float );
	const int GroundOffsetBytes = sizeof( int ) + sizeof( short );

	public string Preset { get; init; } = "";
	public int Revision { get; init; }
	public int NextId { get; init; } = 1;
	public Piece[] Pieces { get; init; } = Array.Empty<Piece>();
	public GroundOffset[] Ground { get; init; } = Array.Empty<GroundOffset>();
	public int[] HiddenScenery { get; init; } = Array.Empty<int>();

	bool IsPlausible => Revision >= 0 && NextId is >= 1 and <= IdLimit && Preset.Length <= MaxPresetKeyLength;

	public static CourseState Capture( Course course ) => new()
	{
		Preset = course.Preset.Key,
		Revision = course.Revision,
		NextId = course.NextId,
		Pieces = course.Pieces.Values.OrderBy( piece => piece.Id ).ToArray(),
		Ground = course.Ground.Edits.OrderBy( edit => edit.Key ).Select( edit => new GroundOffset( edit.Key, edit.Value ) ).ToArray(),
		HiddenScenery = course.HiddenScenery.Order().ToArray()
	};

	public byte[] Encode()
	{
		using var stream = new MemoryStream();
		using var writer = new BinaryWriter( stream );
		writer.Write( FormatVersion );
		writer.Write( Preset );
		writer.Write( Revision );
		writer.Write( NextId );
		WriteList( writer, Pieces, PieceFormat.WritePiece );
		WriteList( writer, Ground, WriteGroundOffset );
		WriteList( writer, HiddenScenery, ( target, index ) => target.Write( index ) );
		writer.Flush();
		return Blob.Pack( stream.ToArray() );
	}

	public static CourseState DecodeOrNull( byte[] packed )
	{
		var content = Blob.UnpackOrNull( packed );
		if ( content == null ) return null;
		try
		{
			using var reader = new BinaryReader( new MemoryStream( content ) );
			if ( reader.ReadByte() != FormatVersion ) return null;
			var state = ReadContents( reader );
			bool reachedEnd = reader.BaseStream.Position == content.Length;
			return reachedEnd && state.IsPlausible ? state : null;
		}
		catch ( Exception ) { return null; }
	}

	static CourseState ReadContents( BinaryReader reader ) => new()
	{
		Preset = reader.ReadString(),
		Revision = reader.ReadInt32(),
		NextId = reader.ReadInt32(),
		Pieces = ReadList( reader, MaxPieces, PieceBytes, PieceFormat.ReadPiece ),
		Ground = ReadList( reader, MaxGroundOffsets, GroundOffsetBytes, ReadGroundOffset ),
		HiddenScenery = ReadList( reader, MaxHiddenScenery, sizeof( int ), source => source.ReadInt32() )
	};

	static void WriteList<T>( BinaryWriter writer, T[] items, Action<BinaryWriter, T> writeItem )
	{
		writer.Write( items.Length );
		foreach ( var item in items ) writeItem( writer, item );
	}

	static T[] ReadList<T>( BinaryReader reader, int maxCount, int itemBytes, Func<BinaryReader, T> readItem )
	{
		int count = reader.ReadInt32();
		long remainingBytes = reader.BaseStream.Length - reader.BaseStream.Position;
		if ( count < 0 || count > maxCount || (long)count * itemBytes > remainingBytes ) throw new InvalidDataException();
		var items = new T[count];
		for ( int i = 0; i < count; i++ ) items[i] = readItem( reader );
		return items;
	}

	static void WriteGroundOffset( BinaryWriter writer, GroundOffset offset )
	{
		writer.Write( offset.Vertex );
		writer.Write( offset.Steps );
	}

	static GroundOffset ReadGroundOffset( BinaryReader reader ) => new( reader.ReadInt32(), reader.ReadInt16() );
}
