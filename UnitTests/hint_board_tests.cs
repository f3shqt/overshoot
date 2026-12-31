[TestClass]
public class HintBoardTests
{
	sealed class FakeTool : ITool
	{
		public string Hint { get; set; } = "";
		public string HintOverride { get; set; }
		public bool IsDraggingLine { get; set; }
		public bool TryStepBack() => false;
		public void Close() { }
	}

	readonly FakeTool inner = new(), outer = new();
	readonly HashSet<string> pressedActions = new();
	readonly HintBoard board;
	int saves;

	public HintBoardTests() => board = new( new HintMemory(), pressedActions.Contains, _ => saves++ );

	void ShowFrame() => board.Show( new[] { inner, outer } );

	[TestMethod]
	public void TheInnermostToolWithAHintIsShown()
	{
		outer.Hint = "R  Rotate";
		ShowFrame();
		Assert.AreEqual( "R  Rotate", board.Shown );

		inner.Hint = "E  Boombox";
		ShowFrame();
		Assert.AreEqual( "E  Boombox", board.Shown );
	}

	[TestMethod]
	public void AnEmptyOverrideStillReplacesTheOtherHints()
	{
		inner.Hint = "E  Boombox";
		outer.HintOverride = "";
		ShowFrame();
		Assert.AreEqual( "", board.Shown );
	}

	[TestMethod]
	public void AKeyUsedOftenEnoughIsNoLongerShown()
	{
		inner.Hint = "R  Rotate";
		ShowFrame();
		pressedActions.Add( "Rotate" );
		for ( int i = 0; i < HintMemory.Enough; i++ ) ShowFrame();
		Assert.AreEqual( "", board.Shown );
		Assert.AreEqual( HintMemory.Enough, saves );
	}

	[TestMethod]
	public void OneLongDragCountsOnce()
	{
		inner.Hint = "Drag for a line";
		ShowFrame();
		inner.IsDraggingLine = true;
		for ( int i = 0; i < HintMemory.Enough + 1; i++ ) ShowFrame();
		Assert.AreEqual( 1, saves );
	}

	[TestMethod]
	public void AKeyPressedAfterTheHintWasClearedTeachesNothing()
	{
		inner.Hint = "R  Rotate";
		ShowFrame();
		board.Clear();
		pressedActions.Add( "Rotate" );
		ShowFrame();
		Assert.AreEqual( 0, saves );
	}
}
