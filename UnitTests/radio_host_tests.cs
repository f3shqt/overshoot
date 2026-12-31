[TestClass]
public class RadioHostTests
{
	const int Cabinet = 1, OtherCabinet = 2, Slot = 0;
	const double Start = 100;

	static readonly byte[] SilentBlock = new RadioAudio( new short[RadioAudio.Rate], RadioAudio.Rate ).Next();

	static RadioHost HostWith( params string[] titles )
	{
		var host = new RadioHost( cabinet => cabinet is Cabinet or OtherCabinet ? new Vector3( cabinet * 100, 0, 0 ) : null, random: new Random( 1 ) );
		host.Publish( Slot, new RadioManifest( 1, titles ), Start );
		return host;
	}

	static string Ask( RadioHost host, RadioAction action, int cabinet = Cabinet, double now = Start ) =>
		host.ControlOrRefuse( new RadioRequest( action, cabinet, host.Tracks[0], false ), now );

	[TestMethod]
	public void SkippingGoesRoundTheTracks()
	{
		var host = HostWith( "a", "b" );
		Assert.IsNull( Ask( host, RadioAction.Pick ) );
		Assert.AreEqual( "a", host.At( Cabinet ).Title );
		Assert.IsNull( Ask( host, RadioAction.Skip, now: Start + 1 ) );
		Assert.AreEqual( "b", host.At( Cabinet ).Title );
		Assert.IsNull( Ask( host, RadioAction.Skip, now: Start + 2 ) );
		Assert.AreEqual( "a", host.At( Cabinet ).Title );
	}

	[TestMethod]
	public void LinkedSpeakersShareOneGroup()
	{
		var host = HostWith( "a" );
		Assert.AreEqual( "Nothing is playing", Ask( host, RadioAction.Link, OtherCabinet ) );
		Ask( host, RadioAction.Pick );
		Assert.IsNull( Ask( host, RadioAction.Link, OtherCabinet ) );
		Assert.AreEqual( host.At( Cabinet ).Id, host.At( OtherCabinet ).Id );
	}

	[TestMethod]
	public void MissingBoomboxesAreRefused() =>
		Assert.AreEqual( "Boombox unavailable", Ask( HostWith( "a" ), RadioAction.Pick, cabinet: 9 ) );

	[TestMethod]
	public void FramesAreAdmittedOnceAndOnlyAtTheAllowedRate()
	{
		var host = HostWith( "a" );
		Ask( host, RadioAction.Pick );
		var group = host.At( Cabinet );
		bool TryAdmit( int sequence, double now ) => host.TryAdmitFrame( Slot, group.Id, group.Epoch, sequence, SilentBlock, now );

		Assert.IsTrue( Enumerable.Range( 1, 6 ).All( sequence => TryAdmit( sequence, Start ) ) );
		Assert.IsFalse( TryAdmit( 7, Start ) );
		Assert.IsTrue( TryAdmit( 7, Start + .05 ) );
		Assert.IsFalse( TryAdmit( 7, Start + 1 ) );
	}

	[TestMethod]
	public void ATrackWithoutFramesIsSkipped()
	{
		var host = HostWith( "a", "b" );
		Ask( host, RadioAction.Pick );
		host.Tick( Start + 26 );
		Assert.AreEqual( "b", host.At( Cabinet ).Title );
	}
}
