[TestClass]
public class SavingTests
{
	sealed class MemoryStorage : ISaveStorage
	{
		readonly Dictionary<string, byte[]> files = new();

		public byte[] ReadOrNull( string path, int maxBytes ) => files.GetValueOrDefault( path );
		public void Write( string path, byte[] data ) => files[path] = data;
		public IEnumerable<string> Folders( string path ) => files.Keys.Select( file => file[..file.LastIndexOf( '/' )] ).Distinct().ToArray();
		public void Delete( string folder )
		{
			foreach ( var file in files.Keys.Where( file => file.StartsWith( folder ) ).ToArray() ) files.Remove( file );
		}

		public void Damage( Func<string, bool> filter )
		{
			foreach ( var file in files.Keys.Where( filter ).ToArray() ) files[file] = new byte[] { 1, 2, 3 };
		}
	}

	static Piece IncompressiblePiece( int id, Random random ) => new( id, PieceKind.Block,
		new Vector3( random.NextSingle() * 8000, random.NextSingle() * 8000, random.NextSingle() * 6000 ),
		new Rotation( random.NextSingle(), random.NextSingle(), random.NextSingle(), random.NextSingle() ).Normal );

	[TestMethod]
	public void AWorldAtThePieceLimitSurvivesSaving()
	{
		var random = new Random( 1 );
		var state = new CourseState
		{
			Preset = "flat",
			NextId = Course.MaxPieces + 1,
			Pieces = Enumerable.Range( 1, Course.MaxPieces ).Select( id => IncompressiblePiece( id, random ) ).ToArray()
		};
		var archive = new Archive( new MemoryStorage() );
		var id = Archive.NewId();

		archive.Save( id, "Full", 0, state );

		var reopened = CourseState.DecodeOrNull( archive.Open( id ).File.EncodedCourse );
		CollectionAssert.AreEqual( state.Pieces, reopened.Pieces );
	}

	[TestMethod]
	public void AWorldAtThePieceLimitSurvivesJoining()
	{
		var random = new Random( 1 );
		var state = new CourseState { Preset = "flat", Pieces = Enumerable.Range( 1, Course.MaxPieces ).Select( id => IncompressiblePiece( id, random ) ).ToArray() };
		var joiner = new WorldChunkJoiner();
		byte[] whole = null;

		foreach ( var chunk in WorldChunk.Split( 1, state.Encode() ) ) joiner.TryComplete( chunk, out whole );

		Assert.AreEqual( Course.MaxPieces, CourseState.DecodeOrNull( whole ).Pieces.Length );
	}

	[TestMethod]
	public void RestoringACapturedCourseLosesNothing()
	{
		var host = TestWorlds.Block( 1 );
		var course = TestWorlds.Flat( host, TestWorlds.PadOn( host, 2 ) );
		course.Apply( new Change { Terrain = new[] { new GroundEdit( 40, 0, -8 ) }, HiddenScenery = new[] { TestWorlds.RockIndex } } );

		var state = CourseState.DecodeOrNull( CourseState.Capture( course ).Encode() );
		var (restored, droppedCount) = CourseRestorer.Restore( state, TestWorlds.FlatPreset );

		Assert.AreEqual( 0, droppedCount );
		Assert.AreEqual( course.Revision, restored.Revision );
		Assert.AreEqual( course.NextId, restored.NextId );
		Assert.IsTrue( CourseRestorer.ChangeBetween( course, restored ).IsEmpty );
	}

	[TestMethod]
	public void RestoringDropsPartsWithoutAMount()
	{
		var orphan = TestWorlds.PadOn( TestWorlds.Block( 99 ), 2 );
		var state = new CourseState { Preset = "flat", NextId = 4, Pieces = new[] { TestWorlds.Block( 1 ), orphan, TestWorlds.PadOn( orphan, 3 ) } };

		var (restored, droppedCount) = CourseRestorer.Restore( state, TestWorlds.FlatPreset );

		Assert.AreEqual( 2, droppedCount );
		CollectionAssert.AreEqual( new[] { 1 }, TestWorlds.SortedIds( restored.Pieces.Values ) );
	}

	[TestMethod]
	public void ADamagedSaveFallsBackToTheOneBefore()
	{
		var storage = new MemoryStorage();
		var archive = new Archive( storage );
		var id = Archive.NewId();
		archive.Save( id, "First", 0, new CourseState { Preset = "flat" } );
		archive.Save( id, "Second", 0, new CourseState { Preset = "flat" } );

		storage.Damage( path => path.EndsWith( "world-b.sav" ) );

		var opened = archive.Open( id );
		Assert.AreEqual( "First", opened.File.Name );
		Assert.IsTrue( opened.RecoveredFromDamage );
	}

	[TestMethod]
	public void DamagedBytesAreRefused()
	{
		var bytes = CourseState.Capture( TestWorlds.Flat( TestWorlds.Block( 1 ) ) ).Encode();
		bytes[^1] ^= 1;
		Assert.IsNull( CourseState.DecodeOrNull( bytes ) );
		Assert.IsNull( CourseState.DecodeOrNull( null ) );
	}
}
