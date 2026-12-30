namespace Overshoot;

/// <summary>The shared course on this machine. It holds plain records and knows nothing about the network.
/// Only <see cref="Session"/> calls Apply, on every machine in the same order.</summary>
public sealed class Course
{
	public const int MaxPieces = 3000;
	const float Bucket = 400;
	public WorldPreset Preset { get; }
	public Ground Ground { get; }
	public IReadOnlyDictionary<int, Piece> Pieces => pieces;
	public IReadOnlySet<int> HiddenScenery => hidden;
	public int Revision { get; private set; }
	public int NextId { get; private set; } = 1;
	/// <summary>Raised after the records changed. Visuals, speakers and riders react to this.</summary>
	public event Action<Change> Applied;
	readonly Dictionary<int, Piece> pieces = new();
	readonly HashSet<int> hidden = new();
	readonly Dictionary<(int, int), List<int>> grid = new();
	readonly Dictionary<int, BBox> bounds = new();
	FlagZone[] flagZones = Array.Empty<FlagZone>();

	public Course( WorldPreset preset )
	{
		Preset = preset;
		Ground = preset.CreateGround();
	}

	public Piece? Find( int id ) => pieces.TryGetValue( id, out var p ) ? p : null;
	public IReadOnlyList<FlagZone> FlagZones => flagZones;
	public BBox BoundsOf( int id ) => bounds[id];

	static IEnumerable<(int, int)> Cells( BBox b )
	{
		for ( int x = (int)MathF.Floor( b.Mins.x / Bucket ); x <= (int)MathF.Floor( b.Maxs.x / Bucket ); x++ )
			for ( int y = (int)MathF.Floor( b.Mins.y / Bucket ); y <= (int)MathF.Floor( b.Maxs.y / Bucket ); y++ )
				yield return (x, y);
	}

	public IEnumerable<Piece> Near( BBox area )
	{
		var seen = new HashSet<int>();
		foreach ( var cell in Cells( area ) )
			if ( grid.TryGetValue( cell, out var list ) )
				foreach ( int id in list )
					if ( Solids.Touch( bounds[id], area ) && seen.Add( id ) ) yield return pieces[id];
	}

	public IEnumerable<Piece> Near( Vector3 point, float radius ) => Near( BBox.FromPositionAndSize( point, radius * 2 ) );

	/// <summary>These parts plus everything fixed to them, for moves and removals.</summary>
	public List<Piece> WithMounted( IEnumerable<int> ids )
	{
		var set = ids.Where( pieces.ContainsKey ).ToHashSet();
		for ( bool grew = true; grew; )
		{
			grew = false;
			foreach ( var p in pieces.Values )
				if ( p.Mount != 0 && set.Contains( p.Mount ) && set.Add( p.Id ) ) grew = true;
		}
		return set.Select( id => pieces[id] ).ToList();
	}

	/// <summary>How far one vertex may move without burying or undermining a build. Heights in inches.</summary>
	public (float Low, float High) VertexRange( int x, int y )
	{
		float now = Ground.Height( x, y ), high = Ground.MaxHeight;
		// Stop well above the depth where riders are fetched back, or standing in a pit counts as falling. The natural
		// ground is always allowed, so the sea bed can be restored.
		float floor = MathF.Max( Preset.KillZ + 120, (Preset.Water ?? float.MinValue) - 100 );
		float low = MathF.Min( MathF.Max( Ground.MinHeight, floor ), MathF.Min( now, Ground.Base( x, y ) ) );
		var at = new Vector3( Ground.X( x ), Ground.X( y ), 0 );
		var area = new BBox( new Vector3( at.x - Ground.Cell + 1, at.y - Ground.Cell + 1, -20000 ), new Vector3( at.x + Ground.Cell - 1, at.y + Ground.Cell - 1, 20000 ) );
		foreach ( var p in Near( area ) )
		{
			var b = bounds[p.Id];
			if ( b.Maxs.z < now - 2 ) continue;
			float under = Ground.HeightAt( (b.Mins.x + b.Maxs.x) / 2, (b.Mins.y + b.Maxs.y) / 2 );
			if ( b.Mins.z <= MathF.Max( under, now ) + 3 ) return (now, now);
			high = MathF.Min( high, MathF.Max( now, b.Mins.z - 4 ) );
		}
		return (low, high);
	}

	/// <summary>Null when the change is allowed, otherwise a few words for the player.
	/// Bodies are the world boxes of riders that must not be trapped.</summary>
	public string Check( Change change, IReadOnlyList<BBox> bodies = null )
	{
		if ( change == null || change.Empty ) return "Nothing to change";
		if ( change.Added.Length > Change.MaxPieces || change.Removed.Length > Change.MaxPieces ) return "Too many pieces at once";
		if ( change.Terrain.Length > Change.MaxTerrain || change.Hidden.Length > Change.MaxScenery || change.Shown.Length > Change.MaxScenery ) return "Too much ground at once";
		var gone = new HashSet<int>();
		foreach ( var p in change.Removed )
			if ( !pieces.TryGetValue( p.Id, out var live ) || live != p || !gone.Add( p.Id ) ) return "Someone changed that first";
		if ( pieces.Count - gone.Count + change.Added.Length > MaxPieces ) return "This world is full";
		var added = new Dictionary<int, Piece>();
		foreach ( var p in change.Added )
			if ( p.Id == 0 || p.Id >= NextId || !added.TryAdd( p.Id, p ) || p.Id > 0 && pieces.ContainsKey( p.Id ) && !gone.Contains( p.Id ) ) return "Someone changed that first";
		bool Exists( int id ) => added.ContainsKey( id ) || pieces.ContainsKey( id ) && !gone.Contains( id );
		if ( gone.Count > 0 )
			foreach ( var p in pieces.Values )
				if ( p.Mount != 0 && gone.Contains( p.Mount ) && !gone.Contains( p.Id ) && !added.ContainsKey( p.Mount ) ) return "Something is fixed to that";

		var fresh = change.Added;
		var boxes = fresh.Select( Solids.Bounds ).ToArray();
		for ( int i = 0; i < fresh.Length; i++ )
		{
			var p = fresh[i];
			if ( p.Mount != 0 && (p.Mount == p.Id || !Exists( p.Mount )) ) return "Nothing to fix it to";
			var b = boxes[i];
			float edge = Ground.Extent;
			if ( b.Mins.x < -edge || b.Mins.y < -edge || b.Maxs.x > edge || b.Maxs.y > edge || b.Maxs.z > Preset.Ceiling ) return "Out of bounds";
			if ( b.Maxs.z < Preset.KillZ + 100 ) return "Too low";
			if ( p.Info.Structure && Buried( p ) ) return "Under the ground";
			foreach ( var other in Near( b ) )
				if ( !gone.Contains( other.Id ) && Clash( p, other ) ) return "Blocked";
			for ( int j = 0; j < i; j++ )
				if ( Solids.Touch( b, boxes[j] ) && Clash( p, fresh[j] ) ) return "Pieces overlap";
			if ( bodies != null && p.Info.Blocks )
				foreach ( var body in bodies )
					if ( Solids.Overlap( p, body ) ) return "Someone is in the way";
		}

		if ( change.Terrain.Length > Change.MaxTerrain ) return "Too much ground at once";
		var touched = new HashSet<int>();
		foreach ( var t in change.Terrain )
		{
			if ( (uint)t.Vertex >= Ground.Vertices || !touched.Add( t.Vertex ) || Ground.Edit( t.Vertex ) != t.Before ) return "The ground changed";
			int x = t.Vertex % (Ground.Cells + 1), y = t.Vertex / (Ground.Cells + 1);
			float height = Ground.Base( x, y ) + t.After * Ground.Step;
			var (low, high) = VertexRange( x, y );
			if ( height < low - .01f || height > high + .01f ) return "A build is in the way";
		}
		var rocks = new HashSet<int>();
		foreach ( int i in change.Hidden )
			if ( (uint)i >= Preset.Scenery.Count || !Preset.Scenery[i].Removable || hidden.Contains( i ) || !rocks.Add( i ) ) return "Already cleared";
		foreach ( int i in change.Shown )
			if ( !hidden.Contains( i ) || !rocks.Add( i ) ) return "Already there";
		return null;
	}

	/// <summary>More than a toe below the surface everywhere under the part.</summary>
	bool Buried( Piece p )
	{
		float top = p.Info.Size.z;
		foreach ( var spot in new Vector3[] { new( 0, 0, top ), new( p.Info.Size.x * .49f, 0, top ), new( -p.Info.Size.x * .49f, 0, top ) } )
		{
			var at = p.Position + p.Rotation * spot;
			if ( !Ground.Solid( at ) || at.z > Ground.HeightAt( at ) + 2 ) return false;
		}
		return true;
	}

	static bool Clash( Piece a, Piece b )
	{
		if ( a.Mount == b.Id || b.Mount == a.Id ) return false;
		// Plates are flush decals. Two plates may not stack, but a plate never blocks a structure.
		if ( a.Info.Pad != b.Info.Pad ) return false;
		return Solids.Overlap( a, b, a.Info.Pad ? 1.5f : .6f );
	}

	/// <summary>Host only. Replace request IDs with permanent ones.</summary>
	public Change Number( Change change, int author )
	{
		int next = NextId;
		var map = change.Added.Where( p => p.Id < 0 ).ToDictionary( p => p.Id, _ => next++ );
		int Map( int id ) => map.TryGetValue( id, out int real ) ? real : id;
		return new Change
		{
			Removed = change.Removed, Terrain = change.Terrain, Hidden = change.Hidden, Shown = change.Shown, Author = author,
			Added = change.Added.Select( p => p with { Id = Map( p.Id ), Mount = Map( p.Mount ), Partner = Map( p.Partner ) } ).ToArray()
		};
	}

	public void Apply( Change change )
	{
		foreach ( var p in change.Removed ) Drop( p.Id );
		foreach ( var p in change.Added )
		{
			Drop( p.Id );
			pieces[p.Id] = p;
			var box = bounds[p.Id] = Solids.Bounds( p );
			foreach ( var cell in Cells( box ) )
			{
				if ( !grid.TryGetValue( cell, out var list ) ) grid[cell] = list = new();
				list.Add( p.Id );
			}
			NextId = Math.Max( NextId, p.Id + 1 );
		}
		foreach ( var t in change.Terrain ) Ground.Set( t.Vertex, t.After );
		hidden.UnionWith( change.Hidden );
		hidden.ExceptWith( change.Shown );
		if ( change.Removed.Concat( change.Added ).Any( p => p.Info.Flag ) ) flagZones = FlagZone.Of( pieces.Values, Find );
		Revision++;
		Applied?.Invoke( change );
	}

	void Drop( int id )
	{
		if ( !pieces.Remove( id ) ) return;
		foreach ( var cell in Cells( bounds[id] ) )
			if ( grid.TryGetValue( cell, out var list ) ) list.Remove( id );
		bounds.Remove( id );
	}

	/// <summary>For snapshots. IDs must not be reused after a load or a late join.</summary>
	public void Resume( int revision, int nextId )
	{
		Revision = revision;
		NextId = Math.Max( NextId, nextId );
	}
}
