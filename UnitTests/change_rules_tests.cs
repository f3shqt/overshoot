[TestClass]
public class ChangeRulesTests
{
	static string ProblemWith( Course course, Change change ) => course.FindProblem( change );

	[TestMethod]
	public void AcceptsAPartInTheOpen() =>
		Assert.IsNull( ProblemWith( TestWorlds.Flat(), new Change { Added = new[] { TestWorlds.Block( -1 ) } } ) );

	[TestMethod]
	public void RefusesAnEmptyChange() =>
		Assert.AreEqual( "Nothing to change", ProblemWith( TestWorlds.Flat(), new Change() ) );

	[TestMethod]
	public void RefusesOverlappingParts()
	{
		var course = TestWorlds.Flat( TestWorlds.Block( 1 ) );
		Assert.AreEqual( "Blocked", ProblemWith( course, new Change { Added = new[] { TestWorlds.Block( -1, 25 ) } } ) );
		Assert.AreEqual( "Pieces overlap", ProblemWith( course, new Change { Added = new[] { TestWorlds.Block( -1, 500 ), TestWorlds.Block( -2, 525 ) } } ) );
	}

	[TestMethod]
	public void RefusesAPartInsideARider()
	{
		var rider = new BBox( new Vector3( -8, -8, 0 ), new Vector3( 8, 8, 72 ) );
		var problem = TestWorlds.Flat().FindProblem( new Change { Added = new[] { TestWorlds.Block( -1 ) } }, new[] { rider } );
		Assert.AreEqual( "Someone is in the way", problem );
	}

	[TestMethod]
	public void RefusesOutdatedRecords()
	{
		var course = TestWorlds.Flat( TestWorlds.Block( 1 ) );
		Assert.AreEqual( "Someone changed that first", ProblemWith( course, new Change { Removed = new[] { TestWorlds.Block( 1, 50 ) } } ) );
	}

	[TestMethod]
	public void AHostCanOnlyGoWithItsMountedParts()
	{
		var host = TestWorlds.Block( 1 );
		var pad = TestWorlds.PadOn( host, 2 );
		var course = TestWorlds.Flat( host, pad );
		Assert.AreEqual( "Something is fixed to that", ProblemWith( course, new Change { Removed = new[] { host } } ) );
		Assert.IsNull( ProblemWith( course, new Change { Removed = new[] { host, pad } } ) );
	}

	[TestMethod]
	public void AHostCanBeReplacedUnderItsMountedParts()
	{
		var host = TestWorlds.Block( 1 );
		var course = TestWorlds.Flat( host, TestWorlds.PadOn( host, 2 ) );
		var moved = host with { Rotation = Placing.QuarterRotation( 1 ) };
		Assert.IsNull( ProblemWith( course, new Change { Removed = new[] { host }, Added = new[] { moved } } ) );
	}

	[TestMethod]
	public void RefusesAPartWithoutItsMount()
	{
		var pad = TestWorlds.PadOn( TestWorlds.Block( 99 ), -1 );
		Assert.AreEqual( "Nothing to fix it to", ProblemWith( TestWorlds.Flat(), new Change { Added = new[] { pad } } ) );
	}

	[TestMethod]
	public void OnlyRemovableSceneryCanBeCleared()
	{
		Assert.IsNull( ProblemWith( TestWorlds.Flat(), new Change { HiddenScenery = new[] { TestWorlds.RockIndex } } ) );
		Assert.AreEqual( "Already cleared", ProblemWith( TestWorlds.Flat(), new Change { HiddenScenery = new[] { TestWorlds.BuoyIndex } } ) );
	}
}
