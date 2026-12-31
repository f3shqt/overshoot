[TestClass]
public class CourseTests
{
	[TestMethod]
	public void UndoingAChangeRestoresTheCourse()
	{
		var block = TestWorlds.Block( 1 );
		var course = TestWorlds.Flat( block );
		var before = CourseState.Capture( course );
		var change = new Change
		{
			Removed = new[] { block },
			Added = new[] { block with { Position = new Vector3( 100, 0, 0 ) }, TestWorlds.Block( 2, 300 ) },
			Terrain = new[] { new GroundEdit( 40, 0, 12 ) },
			HiddenScenery = new[] { TestWorlds.RockIndex }
		};

		course.Apply( change );
		course.Apply( change.Inverse() );

		var after = CourseState.Capture( course );
		CollectionAssert.AreEqual( before.Pieces, after.Pieces );
		CollectionAssert.AreEqual( before.Ground, after.Ground );
		CollectionAssert.AreEqual( before.HiddenScenery, after.HiddenScenery );
	}

	[TestMethod]
	public void NearFindsAMovedPieceOnlyAtItsNewPlace()
	{
		var block = TestWorlds.Block( 1 );
		var course = TestWorlds.Flat( block );

		course.Apply( new Change { Removed = new[] { block }, Added = new[] { block with { Position = new Vector3( 2000, 0, 0 ) } } } );

		Assert.IsFalse( course.Near( Vector3.Zero, 100 ).Any() );
		Assert.AreEqual( 1, course.Near( new Vector3( 2000, 0, 0 ), 100 ).Single().Id );
	}

	[TestMethod]
	public void WithMountedFollowsMountsOfMounts()
	{
		var host = TestWorlds.Block( 1 );
		var pad = TestWorlds.PadOn( host, 2 );
		var padOnPad = TestWorlds.PadOn( pad, 3 );
		var course = TestWorlds.Flat( host, pad, padOnPad, TestWorlds.Block( 4, 500 ) );

		CollectionAssert.AreEqual( new[] { 1, 2, 3 }, TestWorlds.SortedIds( course.WithMounted( new[] { 1 } ) ) );
		CollectionAssert.AreEqual( new[] { 4 }, TestWorlds.SortedIds( course.WithMounted( new[] { 4, 99 } ) ) );
	}

	[TestMethod]
	public void MovingOnlyTheHostKeepsItsMountedParts()
	{
		var host = TestWorlds.Block( 1 );
		var course = TestWorlds.Flat( host, TestWorlds.PadOn( host, 2 ) );

		course.Apply( new Change { Removed = new[] { host }, Added = new[] { host with { Position = new Vector3( 100, 0, 0 ) } } } );

		CollectionAssert.AreEqual( new[] { 1, 2 }, TestWorlds.SortedIds( course.WithMounted( new[] { 1 } ) ) );
	}

	[TestMethod]
	public void RemountingAPartLeavesItsOldHost()
	{
		Piece oldHost = TestWorlds.Block( 1 ), newHost = TestWorlds.Block( 2, 500 );
		var pad = TestWorlds.PadOn( oldHost, 3 );
		var course = TestWorlds.Flat( oldHost, newHost, pad );

		course.Apply( new Change { Removed = new[] { pad }, Added = new[] { TestWorlds.PadOn( newHost, 3 ) } } );

		CollectionAssert.AreEqual( new[] { 1 }, TestWorlds.SortedIds( course.WithMounted( new[] { 1 } ) ) );
		CollectionAssert.AreEqual( new[] { 2, 3 }, TestWorlds.SortedIds( course.WithMounted( new[] { 2 } ) ) );
	}

	[TestMethod]
	public void RemovedPartsAreNoLongerMounted()
	{
		var host = TestWorlds.Block( 1 );
		var pad = TestWorlds.PadOn( host, 2 );
		var course = TestWorlds.Flat( host, pad );

		course.Apply( new Change { Removed = new[] { pad } } );

		CollectionAssert.AreEqual( new[] { 1 }, TestWorlds.SortedIds( course.WithMounted( new[] { 1 } ) ) );
	}

	[TestMethod]
	public void PermanentIdsKeepNewPartsOnTheirNewHost()
	{
		var course = TestWorlds.Flat( TestWorlds.Block( 7 ) );
		var host = TestWorlds.Block( -1, 500 );

		var change = course.WithPermanentIds( new Change { Added = new[] { host, TestWorlds.PadOn( host, -2 ) } }, author: 2 );

		Assert.AreEqual( 8, change.Added[0].Id );
		Assert.AreEqual( 9, change.Added[1].Id );
		Assert.AreEqual( 8, change.Added[1].Mount );
		Assert.AreEqual( 2, change.Author );
	}
}
