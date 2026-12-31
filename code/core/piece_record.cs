using System.IO;

namespace Overshoot;

/// <summary>The byte layout of one part, shared by saves and network messages.</summary>
public static class PieceRecord
{
	public const int SmallestSize = 37;

	public static void Write( BinaryWriter w, Piece p )
	{
		w.Write( p.Id );
		w.Write( (byte)p.Kind );
		w.Write( p.Mount );
		w.Write( p.Position.x ); w.Write( p.Position.y ); w.Write( p.Position.z );
		w.Write( p.Rotation.x ); w.Write( p.Rotation.y ); w.Write( p.Rotation.z ); w.Write( p.Rotation.w );
		w.Write( p.Partner );
		w.Write( p.Settings.Packed );
	}

	public static Piece Read( BinaryReader r ) => ReadWithoutSettings( r ) with { Settings = new( r.ReadUInt64() ) };

	public static Piece ReadWithoutSettings( BinaryReader r ) => ReadWithoutPartner( r ) with { Partner = r.ReadInt32() };

	public static Piece ReadWithoutPartner( BinaryReader r )
	{
		int id = r.ReadInt32();
		var kind = (PieceKind)r.ReadByte();
		int mount = r.ReadInt32();
		var at = new Vector3( r.ReadSingle(), r.ReadSingle(), r.ReadSingle() );
		return new Piece( id, kind, at, new Rotation( r.ReadSingle(), r.ReadSingle(), r.ReadSingle(), r.ReadSingle() ), mount );
	}
}
