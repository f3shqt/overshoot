[TestClass]
public class ChangeFormatTests
{
	[TestMethod]
	public void EncodingKeepsEveryRecord()
	{
		var change = new Change
		{
			Author = 3,
			Removed = new[] { TestWorlds.Block( 1 ) },
			Added = new[] { TestWorlds.Block( -1, 50, 100, 25 ) },
			Terrain = new[] { new GroundEdit( 9, -4, 7 ) },
			HiddenScenery = new[] { 5 },
			ShownScenery = new[] { 6 }
		};

		var decoded = Change.DecodeOrNull( change.Encode() );

		Assert.AreEqual( 3, decoded.Author );
		Assert.IsTrue( Editing.WriteSameRecords( change, decoded ) );
	}

	[TestMethod]
	public void MalformedPiecesAreRefused()
	{
		var unknownKind = TestWorlds.Block( -1 ) with { Kind = (PieceKind)PieceInfo.All.Count };
		var stretched = TestWorlds.Block( -1 ) with { Rotation = new Rotation( 0, 0, 0, 2 ) };
		var nowhere = TestWorlds.Block( -1, float.NaN );
		foreach ( var piece in new[] { unknownKind, stretched, nowhere } )
			Assert.IsNull( Change.DecodeOrNull( new Change { Added = new[] { piece } }.Encode() ) );
	}
}
