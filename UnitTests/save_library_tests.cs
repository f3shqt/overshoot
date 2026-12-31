[TestClass]
public class SaveLibraryTests
{
	readonly MemoryStorage storage = new();
	readonly SaveLibrary library;
	readonly Course course = TestWorlds.Flat( TestWorlds.Block( 1 ) );

	public SaveLibraryTests() => library = new( storage );

	WorldSave SaveNewWorld( string presetName = "Flat" )
	{
		var save = library.StartNew( presetName );
		Assert.IsTrue( save.TryWrite( course ) );
		library.Refresh();
		return save;
	}

	[TestMethod]
	public void NewWorldsGetNamesThatAreNotTaken()
	{
		SaveNewWorld();
		SaveNewWorld();
		Assert.AreEqual( "Flat 3", library.StartNew( "Flat" ).Name );
	}

	[TestMethod]
	public void AnOpenedWorldIsTheOneThatWasSaved()
	{
		SaveNewWorld();
		var opened = library.OpenOrNull( library.Saves.Single() );
		Assert.AreEqual( "Flat", opened.Save.Name );
		CollectionAssert.AreEqual( course.Pieces.Values.ToArray(), opened.State.Pieces );
	}

	[TestMethod]
	public void AWorldThatCannotBeReadIsNotOpened()
	{
		SaveNewWorld();
		var saved = library.Saves.Single();
		storage.Damage( _ => true );
		Assert.IsNull( library.OpenOrNull( saved ) );
	}

	[TestMethod]
	public void AFailedRenameIsExplainedAndASuccessfulOneClearsIt()
	{
		SaveNewWorld();
		var saved = library.Saves.Single();
		storage.Fails = true;
		Assert.IsNull( library.Rename( saved, "Mine" ) );
		Assert.AreNotEqual( "", library.Problem );

		storage.Fails = false;
		Assert.AreEqual( "Mine", library.Rename( saved, "Mine" ).Name );
		Assert.AreEqual( "", library.Problem );
		Assert.AreEqual( "Mine", library.Saves.Single().Name );
	}

	[TestMethod]
	public void ASaveThatFailsStaysOutOfDateUntilItWorks()
	{
		var save = library.StartNew( "Flat" );
		storage.Fails = true;
		Assert.IsFalse( save.TryWrite( course ) );
		Assert.IsTrue( save.LastWriteFailed );
		Assert.IsFalse( save.IsUpToDate( course ) );

		storage.Fails = false;
		Assert.IsTrue( save.TryWrite( course ) );
		Assert.IsFalse( save.LastWriteFailed );
		Assert.IsTrue( save.IsUpToDate( course ) );
	}
}
