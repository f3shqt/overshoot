using System.IO;

namespace Overshoot;

public static class PresenceCodec
{
	const byte Version = 1;
	const int MinBytes = 5, MaxBytes = 1400;

	[Flags]
	enum Contents : byte { Camera = 1, LookPoint = 2, Bounds = 4, Brush = 8, All = Camera | LookPoint | Bounds | Brush }

	const float YawSteps = 65536, PitchStepsPerDegree = 300, MaxPitch = 90;
	const float PositionStepsPerUnit = 16, MaxCoordinate = 500000;
	const float MaxWrittenBrushRadius = 60000, MaxReadBrushRadius = 2000;

	const int KindMask = 31, HeaderIndexShift = 5, HeaderIndexMask = 3, FreelyRotated = 128;
	const float ComponentSteps = 32767, Sqrt2 = 1.41421356f, MinLargestSquared = .2f;

	public static byte[] Encode( PresenceState state )
	{
		using var stream = new MemoryStream();
		using var writer = new BinaryWriter( stream );
		writer.Write( Version );
		writer.Write( (byte)ContentsOf( state ) );
		writer.Write( state.Hand.Value );
		if ( state.Camera is OverheadPose camera ) WriteCamera( writer, camera );
		if ( state.LookPoint is Vector3 lookPoint ) WritePosition( writer, lookPoint );
		if ( state.Preview.BoundsInstead is BBox bounds )
		{
			WritePosition( writer, bounds.Mins );
			WritePosition( writer, bounds.Maxs );
			writer.Write( (ushort)state.Preview.Count );
		}
		if ( state.Brush is BrushRing brush )
		{
			WritePosition( writer, brush.Centre );
			writer.Write( (ushort)Math.Clamp( brush.Radius, 0, MaxWrittenBrushRadius ) );
		}
		WriteList( writer, state.Preview.Parts, WritePart );
		WriteList( writer, state.HeldIds, ( to, id ) => to.Write7BitEncodedInt( id ) );
		writer.Flush();
		return stream.ToArray();
	}

	public static PresenceState DecodeOrNull( ReadOnlySpan<byte> data )
	{
		if ( data.Length is < MinBytes or > MaxBytes ) return null;
		try
		{
			using var stream = new MemoryStream( data.ToArray() );
			using var reader = new BinaryReader( stream );
			var state = ReadState( reader );
			Require( stream.Position == stream.Length );
			return state;
		}
		catch ( Exception ) { return null; }
	}

	static Contents ContentsOf( PresenceState state ) =>
		(state.Camera != null ? Contents.Camera : 0)
		| (state.LookPoint != null ? Contents.LookPoint : 0)
		| (state.Preview.BoundsInstead != null ? Contents.Bounds : 0)
		| (state.Brush != null ? Contents.Brush : 0);

	static PresenceState ReadState( BinaryReader reader )
	{
		Require( reader.ReadByte() == Version );
		var contents = (Contents)reader.ReadByte();
		Require( contents <= Contents.All );
		var hand = new HandCode( reader.ReadByte() );
		Require( hand.IsKnown );

		bool Has( Contents part ) => (contents & part) != 0;
		OverheadPose? camera = Has( Contents.Camera ) ? ReadCamera( reader ) : null;
		Vector3? lookPoint = Has( Contents.LookPoint ) ? ReadPosition( reader ) : null;
		var boundsPreview = Has( Contents.Bounds ) ? ReadBoundsPreview( reader ) : null;
		BrushRing? brush = Has( Contents.Brush ) ? ReadBrush( reader ) : null;
		var parts = ReadList( reader, ReadPart );
		Require( boundsPreview == null || parts.Length == 0 );
		var heldIds = ReadList( reader, ReadHeldId );
		return new()
		{
			Camera = camera,
			LookPoint = lookPoint,
			Hand = hand,
			Preview = boundsPreview ?? new( parts, null, parts.Length ),
			HeldIds = heldIds,
			Brush = brush
		};
	}

	static void Require( bool valid )
	{
		if ( !valid ) throw new FormatException();
	}

	static void WriteList<T>( BinaryWriter writer, IReadOnlyCollection<T> items, Action<BinaryWriter, T> writeItem )
	{
		writer.Write( (byte)Math.Min( items.Count, PresenceState.MaxParts ) );
		foreach ( var item in items.Take( PresenceState.MaxParts ) ) writeItem( writer, item );
	}

	static T[] ReadList<T>( BinaryReader reader, Func<BinaryReader, T> readItem )
	{
		int count = reader.ReadByte();
		Require( count <= PresenceState.MaxParts );
		var items = new T[count];
		for ( int i = 0; i < count; i++ ) items[i] = readItem( reader );
		return items;
	}

	static void WriteCamera( BinaryWriter writer, OverheadPose camera )
	{
		WritePosition( writer, camera.Eye );
		writer.Write( (ushort)(int)MathF.Round( (camera.Yaw % 360 + 360) % 360 / 360 * YawSteps ) );
		writer.Write( (short)MathF.Round( Math.Clamp( camera.Pitch, -MaxPitch, MaxPitch ) * PitchStepsPerDegree ) );
	}

	static OverheadPose ReadCamera( BinaryReader reader )
	{
		var eye = ReadPosition( reader );
		float yaw = reader.ReadUInt16() * 360f / YawSteps;
		float pitch = reader.ReadInt16() / PitchStepsPerDegree;
		Require( MathF.Abs( pitch ) <= MaxPitch );
		return new( eye, yaw, pitch );
	}

	static PartsPreview ReadBoundsPreview( BinaryReader reader )
	{
		var mins = ReadPosition( reader );
		var maxs = ReadPosition( reader );
		int count = reader.ReadUInt16();
		Require( mins.x <= maxs.x && mins.y <= maxs.y && mins.z <= maxs.z );
		Require( count is > PresenceState.MaxParts and <= Change.MaxPieces );
		return new( Array.Empty<Piece>(), new BBox( mins, maxs ), count );
	}

	static BrushRing ReadBrush( BinaryReader reader )
	{
		var centre = ReadPosition( reader );
		float radius = reader.ReadUInt16();
		Require( radius <= MaxReadBrushRadius );
		return new( centre, radius );
	}

	static int ReadHeldId( BinaryReader reader )
	{
		int id = reader.Read7BitEncodedInt();
		Require( id > 0 );
		return id;
	}

	static void WritePosition( BinaryWriter writer, Vector3 position )
	{
		for ( int axis = 0; axis < 3; axis++ ) WriteCoordinate( writer, position[axis] );
	}

	static Vector3 ReadPosition( BinaryReader reader ) =>
		new( ReadCoordinate( reader ), ReadCoordinate( reader ), ReadCoordinate( reader ) );

	static void WriteCoordinate( BinaryWriter writer, float coordinate )
	{
		int steps = float.IsFinite( coordinate ) ? (int)MathF.Round( Math.Clamp( coordinate, -MaxCoordinate, MaxCoordinate ) * PositionStepsPerUnit ) : 0;
		writer.Write( (short)steps );
		writer.Write( (sbyte)(steps >> 16) );
	}

	static float ReadCoordinate( BinaryReader reader )
	{
		int lowBits = reader.ReadUInt16();
		return ((reader.ReadSByte() << 16) | lowBits) / PositionStepsPerUnit;
	}

	static void WritePart( BinaryWriter writer, Piece part )
	{
		int quarter = Placing.QuarterOf( part.Rotation );
		if ( quarter >= 0 )
		{
			writer.Write( (byte)((int)part.Kind | quarter << HeaderIndexShift) );
			WritePosition( writer, part.Position );
			return;
		}
		var components = new float[] { part.Rotation.x, part.Rotation.y, part.Rotation.z, part.Rotation.w };
		int largest = IndexOfLargest( components );
		writer.Write( (byte)((int)part.Kind | largest << HeaderIndexShift | FreelyRotated) );
		WritePosition( writer, part.Position );
		WriteAllButLargest( writer, components, largest );
	}

	static Piece ReadPart( BinaryReader reader )
	{
		byte header = reader.ReadByte();
		var kind = (PieceKind)(header & KindMask);
		int headerIndex = header >> HeaderIndexShift & HeaderIndexMask;
		Require( PieceInfo.IsKnown( kind ) );
		var position = ReadPosition( reader );
		bool freelyRotated = (header & FreelyRotated) != 0;
		return new Piece( 0, kind, position, freelyRotated ? ReadRotation( reader, headerIndex ) : Placing.QuarterRotation( headerIndex ) );
	}

	static int IndexOfLargest( float[] components )
	{
		int largest = 0;
		for ( int i = 1; i < components.Length; i++ )
			if ( MathF.Abs( components[i] ) > MathF.Abs( components[largest] ) ) largest = i;
		return largest;
	}

	// A unit quaternion's largest component follows from the other three, which never exceed 1 / sqrt 2.
	static void WriteAllButLargest( BinaryWriter writer, float[] components, int largest )
	{
		float sign = components[largest] < 0 ? -1 : 1;
		for ( int i = 0; i < components.Length; i++ )
			if ( i != largest ) writer.Write( (short)MathF.Round( Math.Clamp( components[i] * sign * Sqrt2, -1, 1 ) * ComponentSteps ) );
	}

	static Rotation ReadRotation( BinaryReader reader, int largest )
	{
		var components = new float[4];
		float largestSquared = 1;
		for ( int i = 0; i < components.Length; i++ )
		{
			if ( i == largest ) continue;
			components[i] = reader.ReadInt16() / ComponentSteps / Sqrt2;
			largestSquared -= components[i] * components[i];
		}
		Require( largestSquared >= MinLargestSquared );
		components[largest] = MathF.Sqrt( largestSquared );
		return new Rotation( components[0], components[1], components[2], components[3] );
	}
}
