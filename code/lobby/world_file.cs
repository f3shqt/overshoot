using System.IO;

namespace Overshoot;

/// <summary>One saved generation of a world. Nothing about players, audio or this computer goes in here.</summary>
public sealed class WorldFile
{
	public enum Health { Missing, Good, Damaged, Newer }
	const uint Magic = 0x5352564F; // OVRS
	public const int Format = 1, MaxName = 32, MaxBytes = Blob.MaxPacked + 1024;

	public int Generation { get; init; }
	public string Name { get; init; } = "";
	public string Preset { get; init; } = "";
	public long Created { get; init; }
	public long Saved { get; init; }
	public int Pieces { get; init; }
	/// <summary>An encoded <see cref="CourseState"/>.</summary>
	public byte[] Body { get; init; } = Array.Empty<byte>();

	public byte[] Encode()
	{
		using var stream = new MemoryStream();
		using var w = new BinaryWriter( stream );
		w.Write( Magic );
		w.Write( (ushort)Format );
		w.Write( Generation );
		w.Write( Created );
		w.Write( Saved );
		w.Write( CleanName( Name ) );
		w.Write( Preset );
		w.Write( Pieces );
		w.Write( Body.Length );
		w.Write( Body );
		w.Flush();
		w.Write( Blob.Hash( stream.ToArray() ) );
		w.Flush();
		return stream.ToArray();
	}

	public static Health Read( byte[] data, out WorldFile file )
	{
		file = null;
		if ( data == null ) return Health.Missing;
		if ( data.Length is < 16 or > MaxBytes ) return Health.Damaged;
		try
		{
			using var r = new BinaryReader( new MemoryStream( data ) );
			if ( r.ReadUInt32() != Magic ) return Health.Damaged;
			if ( Blob.Hash( data.AsSpan( 0, data.Length - 8 ) ) != BitConverter.ToUInt64( data, data.Length - 8 ) ) return Health.Damaged;
			int format = r.ReadUInt16();
			if ( format > Format ) return Health.Newer;
			if ( format != Format ) return Health.Damaged;
			var read = new WorldFile
			{
				Generation = r.ReadInt32(), Created = r.ReadInt64(), Saved = r.ReadInt64(),
				Name = CleanName( r.ReadString() ), Preset = r.ReadString(), Pieces = r.ReadInt32(),
				Body = r.ReadBytes( Math.Clamp( r.ReadInt32(), 0, data.Length ) )
			};
			long latest = DateTime.MaxValue.Ticks;
			if ( r.BaseStream.Position != data.Length - 8 || read.Generation < 1 || read.Preset.Length is < 1 or > 32 ||
				read.Created < 0 || read.Created > latest || read.Saved < 0 || read.Saved > latest || read.Pieces is < 0 or > Course.MaxPieces ) return Health.Damaged;
			if ( CourseState.Decode( read.Body )?.Preset != read.Preset ) return Health.Damaged;
			file = read;
			return Health.Good;
		}
		catch ( Exception ) { return Health.Damaged; }
	}

	/// <summary>One trimmed line without control characters.</summary>
	public static string CleanName( string name )
	{
		var text = new string( (name ?? "").Select( c => char.IsControl( c ) || char.IsSurrogate( c ) ? ' ' : c ).ToArray() ).Trim();
		return text.Length == 0 ? "World" : text.Length > MaxName ? text[..MaxName].Trim() : text;
	}
}
