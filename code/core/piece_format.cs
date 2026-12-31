using System.IO;

namespace Overshoot;

internal static class PieceFormat
{
	public static void WritePiece( this BinaryWriter writer, Piece piece )
	{
		writer.Write( piece.Id );
		writer.Write( (byte)piece.Kind );
		writer.Write( piece.Mount );
		writer.Write( piece.Position.x );
		writer.Write( piece.Position.y );
		writer.Write( piece.Position.z );
		writer.Write( piece.Rotation.x );
		writer.Write( piece.Rotation.y );
		writer.Write( piece.Rotation.z );
		writer.Write( piece.Rotation.w );
	}

	public static Piece ReadPiece( this BinaryReader reader )
	{
		int id = reader.ReadInt32();
		var kind = (PieceKind)reader.ReadByte();
		int mount = reader.ReadInt32();
		var position = new Vector3( reader.ReadSingle(), reader.ReadSingle(), reader.ReadSingle() );
		var rotation = new Rotation( reader.ReadSingle(), reader.ReadSingle(), reader.ReadSingle(), reader.ReadSingle() );
		return new Piece( id, kind, position, rotation, mount );
	}
}
