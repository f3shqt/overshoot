namespace Overshoot;

internal readonly record struct Platform( int[] DeckIds, int DecksAlong )
{
	public int DeckAt( int along, int across ) => DeckIds[across * DecksAlong + along];
}

internal sealed class Parts
{
	const int DeckSize = 200, DeckThickness = 25, ColumnInset = 25;
	const int BlockHeight = 50, HalfBlockHeight = 25, HeightTolerance = 1;
	const float StripLength = 100, StripSpacingOnTrail = 106;
	public static readonly int[] PadRowOffsets = { -60, 0, 60 };

	readonly Ground ground;
	readonly List<Piece> pieces = new();

	public Parts( Ground ground ) => this.ground = ground;

	public IReadOnlyList<Piece> Pieces => pieces;

	public int Add( PieceKind kind, Vector3 position, float yaw = 0, int mount = 0 ) => Add( kind, position, Rotation.FromYaw( yaw ), mount );

	public int Add( PieceKind kind, Vector3 position, Rotation rotation, int mount = 0 )
	{
		int requestId = -1 - pieces.Count;
		pieces.Add( new Piece( requestId, kind, position, rotation, mount ) );
		return requestId;
	}

	public void AddOnGround( PieceKind kind, float x, float y, float yaw )
	{
		var size = PieceInfo.Of( kind ).Size;
		var (position, rotation) = RestOnGround( x, y, yaw, size.x / 2, size.y / 2 );
		Add( kind, position, rotation );
	}

	(Vector3 Position, Rotation Rotation) RestOnGround( float x, float y, float yaw, float halfLength, float halfWidth )
	{
		var heading = Rotation.FromYaw( yaw );
		Vector3 forward = heading.Forward, left = heading.Left, centre = new( x, y, 0 );
		float HeightAt( float along, float across ) => ground.HeightAt( centre + forward * (along * halfLength) + left * (across * halfWidth) );
		float frontLeft = HeightAt( 1, 1 ), frontRight = HeightAt( 1, -1 ), backLeft = HeightAt( -1, 1 ), backRight = HeightAt( -1, -1 ), middle = HeightAt( 0, 0 );
		float rise = (frontLeft + frontRight - backLeft - backRight) / 4, tilt = (frontLeft + backLeft - frontRight - backRight) / 4;
		var ahead = (forward * halfLength + Vector3.Up * rise).Normal;
		var side = (left * halfWidth + Vector3.Up * tilt).Normal;
		var up = Vector3.Cross( ahead, side ).Normal;
		float average = (frontLeft + frontRight + backLeft + backRight) / 4;
		return (centre.WithZ( average + MathF.Max( 0, middle - average ) ), Rotation.LookAt( ahead, up ));
	}

	public void AddPadRow( PieceKind kind, Vector3 centre, float yaw )
	{
		var left = Rotation.FromYaw( yaw ).Left;
		foreach ( int offset in PadRowOffsets )
		{
			var position = centre + left * offset;
			AddOnGround( kind, position.x, position.y, yaw );
		}
	}

	public void AddStrips( float x, float y, float yaw, int count )
	{
		var step = Rotation.FromYaw( yaw ).Forward * StripLength;
		for ( int i = 0; i < count; i++ ) AddOnGround( PieceKind.BoostStrip, x + step.x * i, y + step.y * i, yaw );
	}

	public void AddStripsAlong( Trail trail, float distance, int count )
	{
		for ( int i = 0; i < count; i++ )
		{
			var (point, yaw) = trail.At( distance + i * StripSpacingOnTrail );
			AddOnGround( PieceKind.BoostStrip, point.x, point.y, yaw );
		}
	}

	public Platform AddPlatform( float minX, float minY, int decksAlong, int decksAcross, float bottom, float top )
	{
		var deckIds = new int[decksAlong * decksAcross];
		for ( int j = 0; j < decksAcross; j++ )
			for ( int i = 0; i < decksAlong; i++ )
				deckIds[j * decksAlong + i] = Add( PieceKind.Deck, new( minX + DeckSize / 2 + i * DeckSize, minY + DeckSize / 2 + j * DeckSize, top - DeckThickness ) );
		for ( int j = 0; j <= decksAcross; j++ )
			for ( int i = 0; i <= decksAlong; i++ )
				AddColumn( minX + ColumnOffset( i, decksAlong ), minY + ColumnOffset( j, decksAcross ), bottom, top - DeckThickness );
		return new Platform( deckIds, decksAlong );
	}

	static int ColumnOffset( int column, int decks ) =>
		column == 0 ? ColumnInset
		: column == decks ? decks * DeckSize - ColumnInset
		: column * DeckSize;

	void AddColumn( float x, float y, float bottom, float top )
	{
		for ( ; top - bottom >= BlockHeight - HeightTolerance; bottom += BlockHeight ) Add( PieceKind.Block, new( x, y, bottom ) );
		if ( top - bottom >= HalfBlockHeight - HeightTolerance ) Add( PieceKind.HalfBlock, new( x, y, bottom ) );
	}
}
