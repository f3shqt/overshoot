using Overshoot;
public static class LobbyChecks
{
	sealed class Memory : IShelf
	{
		public readonly Dictionary<string, byte[]> Files = new();
		public bool Tear;
		public byte[] Read( string path, int limit ) => Files.TryGetValue( path, out var data ) ? data.Length > limit ? Array.Empty<byte>() : data.ToArray() : null;
		public void Write( string path, byte[] data ) => Files[path] = Tear ? data[..(data.Length / 2)] : data.ToArray();
		public IEnumerable<string> Folders( string path ) => Files.Keys.Where( f => f.StartsWith( path + "/" ) ).Select( f => f[..f.LastIndexOf( '/' )] ).Distinct().ToArray();
		public void Delete( string folder ) { foreach ( var f in Files.Keys.Where( f => f.StartsWith( folder + "/" ) ).ToArray() ) Files.Remove( f ); }
	}

	static readonly WorldPreset World = new()
	{
		Key = "test", Cells = 160, Water = null,
		Plant = _ => Enumerable.Range( 0, 60 ).Select( i => new SceneryItem( "slate_stones", new Vector3( i * 40, 3000, 0 ), 0, 1, i % 5 != 0 ) )
	};

	public static void Run( Check c )
	{
		States( c );
		Presets( c );
		Files( c );
		Feed( c );
		Crew( c );
		Hints( c );
	}

	static void Hints( Check c )
	{
		const string Line = "R  Rotate   ·   Drag for a line";
		var hints = new HintMemory();
		c.That( hints.Filter( Line ) == Line && !hints.Notice( Line, _ => false ), "nothing learned yet" );
		for ( int i = 0; i < 3; i++ ) c.That( hints.Notice( Line, k => k == "R" ), "a press counts" );
		c.That( hints.Filter( Line ) == "Drag for a line" && !hints.Notice( Line, k => k == "R" ), "gone after three times" );
		hints = new( hints.Done );
		c.That( hints.Filter( "R  Rotate" ) == "" && hints.Filter( "R  Size 200" ) == "R  Size 200", "remembered, and other uses of the key stay" );
		for ( int i = 0; i < 3; i++ ) hints.Notice( $"Raise   ·   R  Size {i}00", k => k == "R" );
		c.That( hints.Filter( "Raise   ·   R  Size 700" ) == "Raise", "one lesson at every size" );
		c.That( hints.Filter( "Blocked" ) == "Blocked" && hints.Filter( "12 parts   ·   Right click  Cancel" ).StartsWith( "12 parts" ) && hints.Filter( null ) == "", "news always stays" );
		for ( int i = 0; i < 500; i++ ) hints.Notice( $"E  Thing {(char)('A' + i % 26)}{(char)('A' + i / 26)}", _ => true );
		c.That( hints.Done.Count <= 64, "the memory has a limit" );
	}

	/// <summary>A valid random edit made against this copy of the course, or null.</summary>
	static Change Edit( Course course, Random r )
	{
		Change change = null;
		var live = course.Pieces.Values.OrderBy( p => p.Id ).ToArray();
		switch ( r.Next( 6 ) )
		{
			case 0: case 1:
				int n = r.Next( 1, 9 ), row = r.Next( -60, 60 ), column = r.Next( -60, 50 ), level = r.Next( 4 );
				change = new() { Added = Enumerable.Range( 0, n ).Select( i => new Piece( -1 - i, PieceKind.Block, new Vector3( (column + i) * 50 + 25, row * 50 + 25, level * 50 ), Rotation.FromYaw( 90 * r.Next( 4 ) ) ) ).ToArray() };
				break;
			case 2 when live.Length > 0:
				var under = live[r.Next( live.Length )];
				change = new() { Added = new[] { new Piece( -1, PieceKind.BoostStrip, under.Position + Vector3.Up * 50, Rotation.Identity, under.Id ) } };
				break;
			case 3 when live.Length > 0:
				var set = course.WithMounted( new[] { live[r.Next( live.Length )].Id } );
				var by = new Vector3( r.Next( -5, 6 ) * 50, r.Next( -5, 6 ) * 50, 0 );
				change = r.Next( 3 ) == 0 ? new() { Removed = set.ToArray() } : new() { Removed = set.ToArray(), Added = set.Select( p => p with { Position = p.Position + by } ).ToArray() };
				break;
			case 4:
				var g = course.Ground;
				int x = r.Next( 2, 150 ), y = r.Next( 2, 150 );
				change = new() { Terrain = Enumerable.Range( 0, 6 ).Select( i => g.Index( x + i, y ) ).Select( v => new GroundEdit( v, g.Edit( v ), (short)r.Next( -40, 200 ) ) ).ToArray() };
				break;
			case 5:
				int rock = r.Next( 60 );
				change = course.HiddenScenery.Contains( rock ) ? new() { Shown = new[] { rock } } : new() { Hidden = new[] { rock } };
				break;
		}
		return change;
	}

	static Course Random( int edits, int seed )
	{
		var course = new Course( World );
		var r = new Random( seed );
		for ( int i = 0; i < edits; i++ )
			if ( Edit( course, r ) is { } change && course.Check( change ) == null ) course.Apply( course.Number( change, 0 ) );
		return course;
	}

	static void States( Check c )
	{
		var course = Random( 500, 3 );
		c.That( course.Pieces.Count > 100 && course.Ground.Edits.Count > 100 && course.HiddenScenery.Count > 5, $"a varied course: {course.Pieces.Count} parts" );
		var bytes = CourseState.Capture( course ).Encode();
		var back = CourseState.Decode( bytes )?.Build( World, out _ );
		c.That( back != null && CourseState.Hash( back ) == CourseState.Hash( course ), "state round trip" );
		c.That( back.Revision == course.Revision && back.NextId == course.NextId, "revision and next ID survive" );

		// Removed parts must not have their numbers reused.
		var last = course.Pieces.Values.OrderBy( p => p.Id ).Last();
		var lonely = new Change { Removed = course.WithMounted( new[] { last.Id } ).ToArray() };
		course.Apply( lonely );
		CourseState.Decode( CourseState.Capture( course ).Encode() ).Build( World, out int none );
		c.That( none == 0 && CourseState.Decode( CourseState.Capture( course ).Encode() ).Build( World, out _ ).NextId > last.Id, "a removed ID stays used" );

		for ( int cut = 0; cut < bytes.Length; cut += 97 ) c.That( CourseState.Decode( bytes[..cut] ) == null, $"cut at {cut}" );
		var r = new Random( 5 );
		for ( int i = 0; i < 200; i++ )
		{
			var bad = bytes.ToArray();
			bad[r.Next( bad.Length )] ^= (byte)r.Next( 1, 256 );
			c.That( CourseState.Decode( bad ) == null, "an altered payload is refused" );
		}

		// Correctly sealed, but the content is hostile.
		Piece At( int id, Vector3 at, int mount = 0, PieceKind kind = PieceKind.Block ) => new( id, kind, at, Rotation.Identity, mount );
		var hostile = new CourseState
		{
			Preset = "test", NextId = 5, Ground = new[] { (-1, (short)5), (3, (short)4), (3, (short)9), (int.MaxValue, (short)1), (9, short.MaxValue) },
			Hidden = new[] { -4, 1, 1, 0, 999 },
			Pieces = new[]
			{
				At( 1, new( 25, 25, 0 ) ), At( 1, new( 525, 25, 0 ) ), At( 0, default ), At( -9, default ), At( int.MaxValue, default ),
				At( 2, new( float.NaN, 0, 0 ) ), At( 3, new( 1e30f, 0, 0 ) ), At( 4, new( 9000, 0, 0 ) ), At( 6, default, 0, (PieceKind)200 ),
				new Piece( 7, PieceKind.Block, default, new Rotation( 9, 9, 9, 9 ) ), At( 8, new( 25, 25, 50 ), 4, PieceKind.JumpPad ), At( 10, new( 25, 25, 50 ), 8, PieceKind.JumpPad ),
				At( 11, new( 25, 25, 50 ), 1, PieceKind.JumpPad )
			}
		};
		var course2 = CourseState.Decode( hostile.Encode() ).Build( World, out int dropped );
		c.That( course2.Pieces.Keys.Order().SequenceEqual( new[] { 1, 11 } ) && course2.Find( 1 )?.Position.x == 25, $"only sane parts are kept: {string.Join( ",", course2.Pieces.Keys )}" );
		c.That( course2.Ground.Edits.Count == 1 && course2.HiddenScenery.SetEquals( new[] { 1 } ) && course2.NextId == 12, "sane ground, scenery and next ID" );
		c.That( dropped == 11 + 4 + 4, $"everything dropped is counted: {dropped}" );
		var bomb = Blob.Pack( new byte[Blob.MaxRaw + 1] );
		c.That( Blob.Unpack( bomb ) == null, "unpacking has a limit" );

		// Moving a live world to another state.
		var from = Random( 300, 8 );
		var to = Random( 300, 9 );
		from.Apply( CourseState.Between( from, to ) );
		c.That( CourseState.Hash( from ) == CourseState.Hash( to ), "a resync lands on the same course" );
		c.That( CourseState.Between( from, to ).Empty, "nothing left to change" );
	}

	/// <summary>Every preset as it starts must survive a save, or a new world would lose parts on its first load.</summary>
	static void Presets( Check c )
	{
		foreach ( var preset in Worlds.All )
		{
			var course = new Course( preset );
			var starter = preset.Starter( course.Ground ).ToArray();
			if ( starter.Length > 0 ) course.Apply( course.Number( new Change { Added = starter }, -1 ) );
			var back = CourseState.Decode( CourseState.Capture( course ).Encode() ).Build( preset, out int lost );
			c.That( lost == 0 && CourseState.Hash( back ) == CourseState.Hash( course ), $"{preset.Name} loads as it was saved, {lost} lost" );
		}
	}

	static void Files( Check c )
	{
		var disk = new Memory();
		var archive = new Archive( disk );
		var course = Random( 200, 1 );
		var id = Archive.NewId();
		string File( char letter, string world = null ) => $"{Archive.Root}/{world ?? id}/world-{letter}.sav";

		archive.Save( id, "  My\nline  ", 5, CourseState.Capture( course ) );
		var file = archive.Open( id, out bool recovered );
		c.That( file.Name == "My line" && file.Preset == "test" && file.Generation == 1 && file.Created == 5 && !recovered, $"first save: {file.Name}" );
		c.That( CourseState.Hash( CourseState.Decode( file.Body ).Build( World, out _ ) ) == CourseState.Hash( course ), "the saved course comes back" );
		var first = disk.Files[File( 'a' )];
		archive.Save( id, "Two", 5, CourseState.Capture( course ) );
		c.That( disk.Files[File( 'a' )].SequenceEqual( first ) && archive.Open( id, out _ ).Generation == 2, "the previous save is untouched" );
		archive.Save( id, "Three", 5, CourseState.Capture( course ) );
		c.That( disk.Files.Count == 2 && archive.Open( id, out _ ).Name == "Three", "two files take turns" );

		// The newest file is cut off.
		disk.Files[File( 'a' )] = disk.Files[File( 'a' )][..200];
		var torn = disk.Files[File( 'a' )];
		c.That( archive.Open( id, out recovered ).Name == "Two" && recovered, "falls back to the last good file" );
		archive.Save( id, "Four", 5, CourseState.Capture( course ) );
		archive.Save( id, "Five", 5, CourseState.Capture( course ) );
		archive.Save( id, "Six", 5, CourseState.Capture( course ) );
		c.That( disk.Files[File( 'a' )].SequenceEqual( torn ) && disk.Files.Count == 3 && archive.Open( id, out _ ).Name == "Six", "a damaged file is kept as it was" );

		// A write that fails half way.
		disk.Tear = true;
		bool threw = false;
		var before = archive.Open( id, out _ ).Name;
		try { archive.Save( id, "Seven", 5, CourseState.Capture( course ) ); } catch ( SaveException ) { threw = true; }
		disk.Tear = false;
		c.That( threw && archive.Open( id, out _ ).Name == before, "a torn write is reported and the last save stays" );
		archive.Save( id, "Eight", 5, CourseState.Capture( course ) );
		c.That( archive.Open( id, out _ ).Name == "Eight", "saving works again afterwards" );

		var copy = archive.Duplicate( id );
		archive.Rename( id, "Renamed" );
		c.That( archive.Open( copy.Id, out _ ).Name == "Eight copy" && archive.Open( id, out _ ).Name == "Renamed", "duplicate and rename" );
		var ruined = Archive.NewId();
		disk.Files[File( 'a', ruined )] = new byte[40];
		var newer = Archive.NewId();
		var future = archive.Open( id, out _ ).Encode();
		future[4] = 9;
		BitConverter.GetBytes( Blob.Hash( future.AsSpan( 0, future.Length - 8 ) ) ).CopyTo( future, future.Length - 8 );
		disk.Files[File( 'a', newer )] = future;
		c.That( WorldFile.Read( future, out _ ) == WorldFile.Health.Newer, "a newer format is recognised" );
		var list = archive.List();
		c.That( list.Count == 4 && list.Take( 2 ).All( s => s.Usable ) && list.Skip( 2 ).All( s => !s.Usable ), "damaged worlds are listed after the good ones" );
		threw = false;
		try { archive.Save( newer, "x", 1, CourseState.Capture( course ) ); } catch ( SaveException ) { threw = true; }
		c.That( threw && disk.Files[File( 'a', newer )].SequenceEqual( future ) && disk.Files.Keys.Count( k => k.Contains( newer ) ) == 1, "a newer save is never touched" );
		archive.Delete( ruined );
		c.That( archive.List().Count == 3, "delete" );
		foreach ( var evil in new[] { "../../x", "", null } )
		{
			threw = false;
			try { archive.Delete( evil ); } catch ( ArgumentException ) { threw = true; }
			c.That( threw, "only world IDs can be deleted" );
		}
		var r = new Random( 2 );
		for ( int i = 0; i < 300; i++ )
		{
			var bytes = first[..r.Next( first.Length )];
			if ( bytes.Length > 0 ) bytes[r.Next( bytes.Length )] = (byte)r.Next( 256 );
			c.That( WorldFile.Read( bytes, out _ ) == WorldFile.Health.Damaged, "random damage" );
		}

		// The largest world.
		var big = new Course( World );
		var spots = Enumerable.Range( 0, Course.MaxPieces ).Select( i => new Piece( i + 1, (PieceKind)(i % 7), new Vector3( i % 60 * 200 - 6000 + 100, i / 60 * 200 - 6000, i % 3 * 25 ), Rotation.FromYaw( 90 * (i % 4) ) ) ).ToArray();
		big.Apply( new Change { Added = spots, Terrain = Enumerable.Range( 0, big.Ground.Vertices ).Select( v => new GroundEdit( v, 0, (short)(1 + v * 7 % 90) ) ).ToArray() } );
		var clock = System.Diagnostics.Stopwatch.StartNew();
		var full = archive.Save( Archive.NewId(), "Big", 1, CourseState.Capture( big ) );
		long save = clock.ElapsedMilliseconds;
		clock.Restart();
		var opened = archive.Open( full.Id, out _ );
		var built = CourseState.Decode( opened.Body ).Build( World, out dropped );
		long load = clock.ElapsedMilliseconds;
		c.That( dropped == 0 && CourseState.Hash( built ) == CourseState.Hash( big ), $"the largest world comes back, {dropped} dropped" );
		c.That( opened.Encode().Length < 400_000 && save < 1500 && load < 1500, "the largest world stays small and quick" );
		c.Note( $"3000 parts and all ground edited: {opened.Encode().Length / 1024} KB, save {save} ms, load {load} ms" );
	}
	static int dropped;

	static void Feed( Check c )
	{
		var data = Enumerable.Range( 0, 50000 ).Select( i => (byte)(i * 31 >> 3) ).ToArray();
		var parts = Parcel.Split( data );
		var order = Enumerable.Range( 0, parts.Length ).Reverse().ToArray();
		var parcel = new Parcel();
		byte[] whole = null;
		foreach ( int i in order ) { c.That( whole == null, "not finished early" ); parcel.Add( 1, i, parts.Length, parts[i] ); whole = parcel.Add( 1, i, parts.Length, parts[i] ); if ( i != 0 ) continue; }
		c.That( whole == null, "a repeated part does not finish a parcel twice" );
		parcel = new Parcel();
		foreach ( int i in order ) whole = parcel.Add( 2, i, parts.Length, parts[i] ) ?? whole;
		c.That( whole != null && whole.SequenceEqual( data ), "parts join in any order" );
		parcel = new Parcel();
		parcel.Add( 1, 0, parts.Length, parts[0] );
		for ( int i = 0; i < parts.Length; i++ ) { whole = parcel.Add( 2, i, parts.Length, parts[i] ); parcel.Add( 1, 1, parts.Length, new byte[3] ); }
		c.That( whole != null && whole.SequenceEqual( data ), "a newer transfer replaces an unfinished one" );
		c.That( parcel.Add( 3, 0, int.MaxValue, parts[0] ) == null && parcel.Add( 3, -1, 2, parts[0] ) == null && parcel.Add( 3, 0, 1, new byte[Parcel.ChunkSize + 1] ) == null, "impossible parts are ignored" );
		c.That( Parcel.Split( Array.Empty<byte>() ).Length == 1, "even nothing is one part" );

		byte[] B( int i ) => new[] { (byte)i };
		var feed = new ChangeFeed();
		feed.Receive( 11, B( 11 ) );
		feed.Receive( 13, B( 13 ) );
		feed.Receive( 9, B( 9 ) );
		c.That( !feed.Next( out _ ) && !feed.Missing, "nothing is applied before the snapshot" );
		feed.Snapshot( 10 );
		c.That( feed.Next( out var next ) && next[0] == 11 && !feed.Next( out _ ) && feed.Missing, "old ones are dropped and the hole at 12 is noticed" );
		feed.Receive( 12, B( 12 ) );
		c.That( feed.Next( out next ) && next[0] == 12 && feed.Next( out next ) && next[0] == 13 && !feed.Missing, "a late one closes the hole" );
		feed.Receive( 12, B( 99 ) );
		c.That( !feed.Next( out _ ) && feed.Revision == 13 && feed.Waiting == 0, "duplicates do nothing" );
		feed.Hear( 14 );
		c.That( feed.Missing, "a lost final change is noticed" );
		feed.Snapshot( 14 );
		c.That( !feed.Missing && feed.Revision == 14, "a new snapshot settles it" );
		for ( int i = 20; i < 20 + 5000; i++ ) feed.Receive( i, B( 0 ) );
		c.That( !feed.Synced && feed.Waiting < 4097, "the queue has a limit" );

		var allow = new Allowance( 30, 60 );
		int passed = 0;
		for ( int i = 0; i < 1000; i++ ) if ( allow.Take( 5 ) ) passed++;
		c.That( passed == 60 && allow.Take( 5.1 ) && !new Allowance( 1, 0 ).Take( 0 ), $"burst of {passed}" );
		passed = 0;
		allow = new( 30, 60 );
		for ( int i = 0; i < 400; i++ ) if ( allow.Take( i * .05 ) ) passed++;
		c.That( passed == 400, "twenty brush strokes a second are always fine" );
	}

	/// <summary>One machine that only hears the host through a bad line.</summary>
	sealed class Client
	{
		public Course Course;
		public readonly ChangeFeed Feed = new();
		readonly Parcel parcel = new();
		public readonly List<Action> Line = new();
		public int Snapshots;

		public void Chunk( int transfer, int index, int count, byte[] data )
		{
			if ( parcel.Add( transfer, index, count, data ) is not { } whole ) return;
			var state = CourseState.Decode( whole );
			if ( state.Revision < Feed.Revision ) return;
			var fresh = state.Build( World, out _ );
			if ( Course == null ) Course = fresh;
			else
			{
				Course.Apply( CourseState.Between( Course, fresh ) );
				Course.Resume( state.Revision, state.NextId );
			}
			Feed.Snapshot( state.Revision );
			Snapshots++;
		}

		public void Pump()
		{
			while ( Course != null && Feed.Next( out var change ) ) Course.Apply( Change.Decode( change ) );
		}
	}

	static void Crew( Check c )
	{
		var r = new Random( 77 );
		var host = new Course( World );
		var clients = new List<Client> { new(), new() };
		int transfer = 0, accepted = 0, refused = 0;
		void Send( Client to )
		{
			var parts = Parcel.Split( CourseState.Capture( host ).Encode() );
			int id = ++transfer;
			for ( int i = 0; i < parts.Length; i++ ) { int n = i; to.Line.Add( () => to.Chunk( id, n, parts.Length, parts[n] ) ); }
		}
		void Ask( Change change, int author )
		{
			if ( change == null ) return;
			change = Change.Decode( change.Encode() );
			if ( host.Check( change ) != null ) { refused++; return; }
			var final = host.Number( change, author );
			var bytes = final.Encode();
			int revision = host.Revision + 1;
			host.Apply( final );
			accepted++;
			foreach ( var client in clients )
			{
				if ( r.Next( 60 ) == 0 ) continue;
				client.Line.Add( () => client.Feed.Receive( revision, bytes ) );
				if ( r.Next( 20 ) == 0 ) client.Line.Add( () => client.Feed.Receive( revision, bytes ) );
			}
		}
		foreach ( var client in clients ) Send( client );
		for ( int step = 0; step < 1200; step++ )
		{
			if ( step == 600 ) { var late = new Client(); clients.Add( late ); Send( late ); }
			Ask( Edit( host, r ), 0 );
			for ( int i = 0; i < clients.Count; i++ )
			{
				var client = clients[i];
				// Ideas come from the client's own, slightly old, copy.
				if ( client.Course != null && r.Next( 3 ) == 0 ) Ask( Edit( client.Course, r ), i + 1 );
				for ( int n = r.Next( 4 ); n > 0 && client.Line.Count > 0; n-- )
				{
					int at = r.Next( Math.Min( 3, client.Line.Count ) );
					var message = client.Line[at];
					client.Line.RemoveAt( at );
					message();
				}
				client.Pump();
				if ( client.Feed.Missing && client.Feed.Waiting > 12 && client.Line.Count < 40 ) Send( client );
			}
		}
		for ( int round = 0; round < 3; round++ )
			foreach ( var client in clients )
			{
				foreach ( var message in client.Line.ToArray() ) message();
				client.Line.Clear();
				client.Pump();
				client.Feed.Hear( host.Revision );
				if ( client.Feed.Missing || client.Course == null ) Send( client );
			}
		ulong wanted = CourseState.Hash( host );
		c.That( accepted > 500 && refused > 5, $"{accepted} accepted and {refused} refused" );
		for ( int i = 0; i < clients.Count; i++ )
			c.That( clients[i].Course != null && CourseState.Hash( clients[i].Course ) == wanted && clients[i].Course.Revision == host.Revision && clients[i].Course.NextId == host.NextId, $"client {i + 1} ends with the host's course" );
		c.Note( $"{accepted} changes, {refused} refused, {host.Pieces.Count} parts, snapshots {string.Join( "/", clients.Select( x => x.Snapshots ) )}" );
	}
}
