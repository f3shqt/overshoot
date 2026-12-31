[TestClass]
public class MovementRulesTests
{
	const float StepSeconds = 1 / 50f;
	static readonly Vector3 DownhillAlongX = new Vector3( 1, 0, 2 ).Normal;

	[TestMethod]
	public void AlongSurfaceStaysOnTheSlope()
	{
		var velocity = MovementRules.AlongSurface( new Vector3( 300, 40, 0 ), DownhillAlongX );
		Assert.AreEqual( 0, Vector3.Dot( velocity, DownhillAlongX ), .01f );
		Assert.IsTrue( velocity.z < 0 );
	}

	[TestMethod]
	public void SlopesPullDownhill()
	{
		var velocity = MovementRules.ApplySlopeGravity( Vector3.Zero, DownhillAlongX, 1, StepSeconds );
		Assert.IsTrue( velocity.x > 0 );
		Assert.AreEqual( 0, velocity.z );
	}

	[TestMethod]
	public void TurningKeepsSpeed()
	{
		var velocity = MovementRules.TurnTowards( new Vector3( 600, 0, 0 ), new Vector3( 0, 320, 0 ), 1, StepSeconds );
		Assert.AreEqual( 600, velocity.Length, .01f );
		Assert.IsTrue( velocity.y > 0 );
	}

	[TestMethod]
	public void SlidingNeedsSpeedToStartButLessToContinue()
	{
		Assert.IsFalse( MovementRules.IsSliding( wasSliding: false, crouching: true, speed: 150, grade: 0 ) );
		Assert.IsTrue( MovementRules.IsSliding( wasSliding: true, crouching: true, speed: 150, grade: 0 ) );
		Assert.IsFalse( MovementRules.IsSliding( wasSliding: true, crouching: false, speed: 500, grade: 0 ) );
	}

	[TestMethod]
	public void SpeedGainIsCappedAtTheFasterOfSprintAndBefore()
	{
		Assert.AreEqual( MovementRules.SprintSpeed, MovementRules.CapSpeedGain( new Vector3( 900, 0, 0 ), 100 ).Length, .01f );
		Assert.AreEqual( 700, MovementRules.CapSpeedGain( new Vector3( 900, 0, 0 ), 700 ).Length, .01f );
	}
}
