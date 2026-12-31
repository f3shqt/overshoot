namespace Overshoot;

public sealed class Course
{
	public const int MaxPieces = 10000000;
	const float GridCell = 400, ColumnHalfHeight = 20000;
	const float LowestTopAboveKillZ = 100;
	const float DigFloorAboveKillZ = 120, DigFloorUnderSea = 100;
	const float BuriedDepth = 2, RestingGap = 3, HeadroomUnderPiece = 4;

	public WorldPreset Preset { get; }
	public Ground Ground { get; }
	public IReadOnlyDictionary<int, Piece> Pieces => pieces;
	public IReadOnlySet<int> HiddenScenery => hiddenScenery;
	public int Revision { get; private set; }
	public int NextId { get; private set; } = 1;
	public event Action<Change> Applied;

	readonly Dictionary<int, Piece> pieces = new();
	readonly HashSet<int> hiddenScenery = new();
	readonly Dictionary<(int, int), List<int>> grid = new();
	readonly Dictionary<int, BBox> bounds = new();

	public Course( WorldPreset preset )
	{
		Preset = preset;
		Ground = preset.CreateGround();
	}

	public Piece? Find( int id ) => pieces.TryGetValue( id, out var piece ) ? piece : null;
	public BBox BoundsOf( int id ) => bounds[id];

	public IEnumerable<Piece> Near( BBox area )
	{
		var seen = new HashSet<int>();
		foreach ( var cell in GridCells( area ) )
			if ( grid.TryGetValue( cell, out var ids ) )
				foreach ( int id in ids )
					if ( Solids.Touch( bounds[id], area ) && seen.Add( id ) ) yield return pieces[id];
	}

	public IEnumerable<Piece> Near( Vector3 point, float radius ) => Near( BBox.FromPositionAndSize( point, radius * 2 ) );

	public bool HasSolidPieceIn( BBox box, float skin = Solids.TouchSkin ) =>
		Near( box ).Any( piece => !piece.Info.IsPad && Solids.Overlap( piece, box, skin ) );

	public List<Piece> WithMounted( IEnumerable<int> ids )
	{
		var found = ids.Where( pieces.ContainsKey ).ToHashSet();
		int previousCount;
		do
		{
			previousCount = found.Count;
			foreach ( var piece in pieces.Values )
				if ( piece.IsMounted && found.Contains( piece.Mount ) ) found.Add( piece.Id );
		}
		while ( found.Count > previousCount );
		return found.Select( id => pieces[id] ).ToList();
	}

	internal bool IsOutOfBounds( BBox box ) =>
		box.Mins.x < -Ground.Extent || box.Mins.y < -Ground.Extent || box.Maxs.x > Ground.Extent || box.Maxs.y > Ground.Extent || box.Maxs.z > Preset.Ceiling;

	internal bool IsTooLow( BBox box ) => box.Maxs.z < Preset.KillZ + LowestTopAboveKillZ;

	public (float Low, float High) VertexRange( int x, int y )
	{
		float current = Ground.Height( x, y ), high = Ground.MaxHeight;
		foreach ( var piece in Near( ColumnAround( x, y ) ) )
		{
			var box = bounds[piece.Id];
			if ( box.Maxs.z < current - BuriedDepth ) continue;
			float groundUnderPiece = Ground.HeightAt( (box.Mins.x + box.Maxs.x) / 2, (box.Mins.y + box.Maxs.y) / 2 );
			bool restsOnGround = box.Mins.z <= MathF.Max( groundUnderPiece, current ) + RestingGap;
			if ( restsOnGround ) return (current, current);
			high = MathF.Min( high, MathF.Max( current, box.Mins.z - HeadroomUnderPiece ) );
		}
		return (LowestDig( x, y ), high);
	}

	// Dug pits stop well above the depth where riders are fetched back, or standing in one would count as falling.
	// The preset's own ground is always allowed, so the sea bed can be restored.
	float LowestDig( int x, int y )
	{
		float floor = MathF.Max( Preset.KillZ + DigFloorAboveKillZ, (Preset.Water ?? float.MinValue) - DigFloorUnderSea );
		return MathF.Min( MathF.Max( Ground.MinHeight, floor ), MathF.Min( Ground.Height( x, y ), Ground.BaseHeight( x, y ) ) );
	}

	BBox ColumnAround( int x, int y )
	{
		float centreX = Ground.PositionOf( x ), centreY = Ground.PositionOf( y );
		return new BBox(
			new Vector3( centreX - Ground.Cell + 1, centreY - Ground.Cell + 1, -ColumnHalfHeight ),
			new Vector3( centreX + Ground.Cell - 1, centreY + Ground.Cell - 1, ColumnHalfHeight ) );
	}

	public string FindProblem( Change change, IReadOnlyList<BBox> bodies = null ) => ChangeRules.FindProblem( this, change, bodies );

	public Change WithPermanentIds( Change change, int author )
	{
		int nextId = NextId;
		var permanentIds = change.Added.Where( piece => piece.Id < 0 ).ToDictionary( piece => piece.Id, _ => nextId++ );
		int Permanent( int id ) => permanentIds.TryGetValue( id, out int permanent ) ? permanent : id;
		return new Change
		{
			Removed = change.Removed, Terrain = change.Terrain, HiddenScenery = change.HiddenScenery, ShownScenery = change.ShownScenery, Author = author,
			Added = change.Added.Select( piece => piece with { Id = Permanent( piece.Id ), Mount = Permanent( piece.Mount ) } ).ToArray()
		};
	}

	public void Apply( Change change )
	{
		foreach ( var piece in change.Removed ) Remove( piece.Id );
		foreach ( var piece in change.Added ) AddOrReplace( piece );
		foreach ( var edit in change.Terrain ) Ground.Set( edit.Vertex, edit.StepsAfter );
		hiddenScenery.UnionWith( change.HiddenScenery );
		hiddenScenery.ExceptWith( change.ShownScenery );
		Revision++;
		Applied?.Invoke( change );
	}

	void AddOrReplace( Piece piece )
	{
		Remove( piece.Id );
		var box = Solids.Bounds( piece );
		pieces[piece.Id] = piece;
		bounds[piece.Id] = box;
		foreach ( var cell in GridCells( box ) )
		{
			if ( !grid.TryGetValue( cell, out var ids ) ) grid[cell] = ids = new();
			ids.Add( piece.Id );
		}
		NextId = Math.Max( NextId, piece.Id + 1 );
	}

	void Remove( int id )
	{
		if ( !pieces.Remove( id ) ) return;
		foreach ( var cell in GridCells( bounds[id] ) )
			if ( grid.TryGetValue( cell, out var ids ) ) ids.Remove( id );
		bounds.Remove( id );
	}

	static IEnumerable<(int, int)> GridCells( BBox box )
	{
		for ( int x = GridIndex( box.Mins.x ); x <= GridIndex( box.Maxs.x ); x++ )
			for ( int y = GridIndex( box.Mins.y ); y <= GridIndex( box.Maxs.y ); y++ )
				yield return (x, y);
	}

	static int GridIndex( float position ) => (int)MathF.Floor( position / GridCell );

	public void Resume( int revision, int nextId )
	{
		Revision = revision;
		NextId = Math.Max( NextId, nextId );
	}
}
