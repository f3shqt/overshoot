[TestClass]
public class AllowanceTests
{
	[TestMethod]
	public void ABurstRunsOutAndRefillsOverTime()
	{
		var allowance = new Allowance( perSecond: 2, burst: 3 );
		Assert.IsTrue( Enumerable.Range( 0, 3 ).All( _ => allowance.Take( 10 ) ) );
		Assert.IsFalse( allowance.Take( 10 ) );
		Assert.IsTrue( allowance.Take( 10.5 ) );
		Assert.IsFalse( allowance.Take( 10.5 ) );
	}

	[TestMethod]
	public void WaitingNeverSavesUpMoreThanABurst()
	{
		var allowance = new Allowance( perSecond: 2, burst: 3 );
		allowance.Take( 0 );
		Assert.AreEqual( 3, Enumerable.Range( 0, 10 ).Count( _ => allowance.Take( 1000 ) ) );
	}
}
