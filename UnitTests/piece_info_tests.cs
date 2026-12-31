[TestClass]
public class PieceInfoTests
{
	[TestMethod]
	public void TheCatalogueIsInKindOrder()
	{
		foreach ( var kind in Enum.GetValues<PieceKind>() ) Assert.AreEqual( kind, PieceInfo.Of( kind ).Kind );
		Assert.AreEqual( Enum.GetValues<PieceKind>().Length, PieceInfo.All.Count );
	}

	[TestMethod]
	public void EveryKindSurvivesThePresenceFormat()
	{
		var parts = PieceInfo.All.Select( info => new Piece( 0, info.Kind, Vector3.Zero, Rotation.Identity ) ).ToArray();
		var decoded = PresenceCodec.DecodeOrNull( PresenceCodec.Encode( new PresenceState { Preview = PartsPreview.Of( parts ) } ) );
		CollectionAssert.AreEqual( parts, decoded.Preview.Parts );
	}
}
