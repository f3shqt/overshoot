[TestClass]
public class SnappingTests
{
	static readonly Vector3 HighAbove = new( 0, 0, 1000 );

	static Aim AimDownAt( Course course, float x, float y ) => Aiming.Cast( course, HighAbove + new Vector3( x, y, 0 ), Vector3.Down, 5000 );

	static Piece Place( Course course, PieceKind kind, float x, float y, int facing = 0 )
	{
		var spot = Placing.At( course, AimDownAt( course, x, y ), new Hand( kind, facing ) );
		Assert.IsNull( spot.Problem );
		return spot.Piece;
	}

	[TestMethod]
	public void StructuresSnapToTheGridOnTheGround()
	{
		var piece = Place( TestWorlds.Flat(), PieceKind.Block, 33, 61 );
		Assert.AreEqual( new Vector3( 25, 75, 0 ), piece.Position );
	}

	[TestMethod]
	public void EveryStructureCanStandOnOpenGround()
	{
		var course = TestWorlds.Flat();
		foreach ( var info in PieceInfo.All.Where( info => info.IsStructure ) )
			Assert.IsNull( course.FindProblem( Placing.Request( new[] { Place( course, info.Kind, 10, 10 ) } ) ), info.Name );
	}

	[TestMethod]
	public void EveryPadFixesItselfToADeck()
	{
		var deck = new Piece( 1, PieceKind.Deck, Vector3.Zero, Rotation.Identity );
		var course = TestWorlds.Flat( deck );
		foreach ( var info in PieceInfo.All.Where( info => info.IsPad ) )
		{
			var pad = Place( course, info.Kind, 10, 10 );
			Assert.AreEqual( deck.Id, pad.Mount, info.Name );
			Assert.AreEqual( deck.Info.Size.z, pad.Position.z, .01f, info.Name );
		}
	}

	[TestMethod]
	public void PadsOnABankedTurnStayWhereTheyAreAimed()
	{
		var course = TestWorlds.Flat( new Piece( 1, PieceKind.BankedTurn, Vector3.Zero, Rotation.Identity ) );
		var middleOfLane = BankedTurn.Point( .5f, .5f );
		var aim = AimDownAt( course, middleOfLane.x, middleOfLane.y );

		var spot = Placing.At( course, aim, new Hand( PieceKind.JumpPad ) );

		Assert.AreEqual( 1, spot.Piece.Mount );
		Assert.AreEqual( aim.Point, spot.Piece.Position );
	}

	[TestMethod]
	public void ReboundPlatesPreferANearbyWallButNotABankedTurn()
	{
		var wall = new Piece( 1, PieceKind.Block, new Vector3( 25, 25, 0 ), Rotation.Identity );
		var beside = new Aim( true, new Vector3( 80, 25, 0 ), Vector3.Up, 0, null, 0, new Vector3( 400, 25, 60 ) );
		var turn = new Piece( 1, PieceKind.BankedTurn, new Vector3( 25, 25, 0 ), Rotation.Identity );
		var besideTurn = beside with { Point = new Vector3( 25 + BankedTurn.Outer / 2 + 20, 25, 0 ) };

		Assert.AreEqual( wall.Id, Placing.At( TestWorlds.Flat( wall ), beside, new Hand( PieceKind.Rebound ) ).Piece.Mount );
		Assert.AreEqual( 0, Placing.At( TestWorlds.Flat( turn ), besideTurn, new Hand( PieceKind.Rebound ) ).Piece.Mount );
	}

	[TestMethod]
	public void ABoomboxFacesWhoeverPlacesIt()
	{
		var boombox = Place( TestWorlds.Flat(), PieceKind.Boombox, 10, 10 );
		Assert.IsTrue( Vector3.Dot( boombox.Rotation.Forward, Vector3.Backward ) > .999f );
		Assert.AreEqual( 0, Placing.WrapQuarter( Editing.HandHolding( boombox ).FineTurns ) );
	}

	[TestMethod]
	public void OnlySomePartsCanBeDraggedIntoALine()
	{
		var farDiagonal = new Vector3( 2000, 2000, 0 );
		foreach ( var info in PieceInfo.All )
		{
			var first = new Piece( -1, info.Kind, Vector3.Zero, Rotation.Identity );
			bool staysSingle = info.Kind is PieceKind.BankedTurn or PieceKind.Boombox;
			Assert.AreEqual( staysSingle, DragFill.Count( first, farDiagonal ) == default, info.Name );
		}
	}

	[TestMethod]
	public void CopyingKeepsMountsWithinTheSet()
	{
		var host = TestWorlds.Block( 5 );
		var copy = Editing.Copy( new[] { host, TestWorlds.PadOn( host, 6 ) } );
		Assert.AreEqual( copy.Added[0].Id, copy.Added[1].Mount );
		Assert.IsTrue( copy.Added.All( piece => piece.Id < 0 ) );
	}
}
