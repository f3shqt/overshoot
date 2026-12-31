using System.IO;

namespace Overshoot;

public readonly record struct GroundEdit( int Vertex, short StepsBefore, short StepsAfter )
{
	internal GroundEdit Reversed => new( Vertex, StepsAfter, StepsBefore );
}

/// <summary>In a request, new parts have negative IDs and the host numbers them. A moved part is in both Removed and
/// Added under the same positive ID, so its speaker group survives the move.</summary>
public sealed class Change
{
	public const int MaxPieces = 512, MaxTerrain = 4096, MaxScenery = 512;
	const byte Format = 1;
	const int MinEncodedBytes = 12, MaxEncodedBytes = 256 * 1024;

	public Piece[] Removed { get; init; } = Array.Empty<Piece>();
	public Piece[] Added { get; init; } = Array.Empty<Piece>();
	public GroundEdit[] Terrain { get; init; } = Array.Empty<GroundEdit>();
	public int[] HiddenScenery { get; init; } = Array.Empty<int>();
	public int[] ShownScenery { get; init; } = Array.Empty<int>();
	public int Author { get; set; } = -1;

	public bool IsEmpty => Removed.Length + Added.Length + Terrain.Length + HiddenScenery.Length + ShownScenery.Length == 0;

	public Change Inverse() => new()
	{
		Removed = Added, Added = Removed, HiddenScenery = ShownScenery, ShownScenery = HiddenScenery,
		Terrain = Terrain.Select( edit => edit.Reversed ).ToArray()
	};

	public byte[] Encode()
	{
		using var stream = new MemoryStream();
		using var writer = new BinaryWriter( stream );
		writer.Write( Format );
		writer.Write( (sbyte)Author );
		WriteList( writer, Removed, writer.WritePiece );
		WriteList( writer, Added, writer.WritePiece );
		WriteList( writer, Terrain, edit => WriteGroundEdit( writer, edit ) );
		WriteList( writer, HiddenScenery, writer.Write );
		WriteList( writer, ShownScenery, writer.Write );
		writer.Flush();
		return stream.ToArray();
	}

	public static Change DecodeOrNull( byte[] data )
	{
		if ( data == null || data.Length is < MinEncodedBytes or > MaxEncodedBytes ) return null;
		try
		{
			using var reader = new BinaryReader( new MemoryStream( data ) );
			if ( reader.ReadByte() != Format ) return null;
			return new Change
			{
				Author = reader.ReadSByte(),
				Removed = ReadList( reader, MaxPieces, ReadValidPiece ),
				Added = ReadList( reader, MaxPieces, ReadValidPiece ),
				Terrain = ReadList( reader, MaxTerrain, ReadGroundEdit ),
				HiddenScenery = ReadList( reader, MaxScenery, source => source.ReadInt32() ),
				ShownScenery = ReadList( reader, MaxScenery, source => source.ReadInt32() )
			};
		}
		catch ( Exception ) { return null; }
	}

	static void WriteList<T>( BinaryWriter writer, T[] items, Action<T> writeItem )
	{
		writer.Write( (ushort)items.Length );
		foreach ( var item in items ) writeItem( item );
	}

	static T[] ReadList<T>( BinaryReader reader, int limit, Func<BinaryReader, T> readItem )
	{
		int count = reader.ReadUInt16();
		if ( count > limit ) throw new InvalidDataException();
		var items = new T[count];
		for ( int i = 0; i < count; i++ ) items[i] = readItem( reader );
		return items;
	}

	static void WriteGroundEdit( BinaryWriter writer, GroundEdit edit )
	{
		writer.Write( edit.Vertex );
		writer.Write( edit.StepsBefore );
		writer.Write( edit.StepsAfter );
	}

	static GroundEdit ReadGroundEdit( BinaryReader reader ) => new( reader.ReadInt32(), reader.ReadInt16(), reader.ReadInt16() );

	static Piece ReadValidPiece( BinaryReader reader )
	{
		var piece = reader.ReadPiece();
		if ( !PieceInfo.IsKnown( piece.Kind ) || !piece.IsFinite || !piece.HasUnitRotation ) throw new InvalidDataException();
		return piece;
	}
}
