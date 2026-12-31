static class TestWorlds
{
	public static WorldPreset FlatPreset { get; } = new() { Key = "flat", Name = "Flat", PlaceScenery = _ => new[] { Rock, Buoy } };

	public const int RockIndex = 0, BuoyIndex = 1;
	static readonly SceneryItem Rock = new( "rock", new Vector3( 1000, 1000, 0 ), 0, 1, Removable: true );
	static readonly SceneryItem Buoy = new( "buoy", new Vector3( -1000, 1000, 0 ), 0, 1, Removable: false );

	public static Course Flat( params Piece[] pieces )
	{
		var course = new Course( FlatPreset );
		if ( pieces.Length > 0 ) course.Apply( new Change { Added = pieces } );
		return course;
	}

	public static Piece Block( int id, float x = 0, float y = 0, float z = 0 ) => new( id, PieceKind.Block, new Vector3( x, y, z ), Rotation.Identity );

	public static Piece PadOn( Piece host, int id, PieceKind kind = PieceKind.JumpPad ) =>
		new( id, kind, host.Position + Vector3.Up * host.Info.Size.z, Rotation.Identity, host.Id );

	public static int[] SortedIds( IEnumerable<Piece> pieces ) => pieces.Select( piece => piece.Id ).Order().ToArray();
}
