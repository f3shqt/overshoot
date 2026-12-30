namespace Overshoot;

/// <summary>Turns the height field into flat-shaded triangles, 16 cells at a time. No scene access.</summary>
internal sealed class GroundMesh
{
	public const int Chunk = 16;
	readonly WorldLook look;
	readonly Ground ground;
	/// <summary>Floating islands only. Distance in cells from the rim, and which edges have a neighbour.</summary>
	readonly float[] inset;
	readonly HashSet<(int, int)> joined;
	public int Across => (ground.Cells + Chunk - 1) / Chunk;

	public GroundMesh( WorldLook look, Ground ground )
	{
		this.look = look;
		this.ground = ground;
		if ( look.Preset.Land == null ) return;
		joined = new();
		for ( int y = 0; y < ground.Cells; y++ )
			for ( int x = 0; x < ground.Cells; x++ )
				foreach ( var (a, b, c) in Cell( x, y ) )
				{
					joined.Add( (a, b) );
					joined.Add( (b, c) );
					joined.Add( (c, a) );
				}
		int w = ground.Cells + 1;
		inset = new float[w * w];
		Array.Fill( inset, 1000 );
		foreach ( var (a, b) in joined )
			if ( !joined.Contains( (b, a) ) ) inset[a] = inset[b] = 0;
		// Two sweeps are enough for a rounded underside.
		for ( int y = 0; y < w; y++ )
			for ( int x = 0; x < w; x++ ) Pull( x, y, -1 );
		for ( int y = w - 1; y >= 0; y-- )
			for ( int x = w - 1; x >= 0; x-- ) Pull( x, y, 1 );
		void Pull( int x, int y, int s )
		{
			foreach ( var (dx, dy, d) in new[] { (s, 0, 1f), (0, s, 1f), (s, s, 1.414f), (-s, s, 1.414f) } )
				if ( ground.Inside( x + dx, y + dy ) )
					inset[ground.Index( x, y )] = MathF.Min( inset[ground.Index( x, y )], inset[ground.Index( x + dx, y + dy )] + d );
		}
	}

	/// <summary>Chunks that share a vertex. A corner vertex touches four.</summary>
	public IEnumerable<int> ChunksOf( int vertex )
	{
		int x = vertex % (ground.Cells + 1), y = vertex / (ground.Cells + 1);
		for ( int j = Math.Max( 0, y - 1 ) / Chunk; j <= Math.Min( ground.Cells - 1, y ) / Chunk; j++ )
			for ( int i = Math.Max( 0, x - 1 ) / Chunk; i <= Math.Min( ground.Cells - 1, x ) / Chunk; i++ )
				yield return j * Across + i;
	}

	/// <summary>Triangles of one cell as vertex indices, anticlockwise from above. An empty cell in an inside corner
	/// gets half a cell, which clips the stairs off an island's outline.</summary>
	IEnumerable<(int, int, int)> Cell( int x, int y )
	{
		int a = ground.Index( x, y ), b = a + 1, d = ground.Index( x, y + 1 ), c = d + 1;
		if ( ground.Solid( x, y ) )
		{
			yield return (a, b, c);
			yield return (a, c, d);
			yield break;
		}
		if ( look.Preset.Land == null ) yield break;
		bool west = ground.Solid( x - 1, y ), east = ground.Solid( x + 1, y ), south = ground.Solid( x, y - 1 ), north = ground.Solid( x, y + 1 );
		if ( west && south && !east && !north ) yield return (a, b, d);
		else if ( east && south && !west && !north ) yield return (a, b, c);
		else if ( east && north && !west && !south ) yield return (b, c, d);
		else if ( west && north && !east && !south ) yield return (a, c, d);
	}

	Vector3 Top( int v )
	{
		int w = ground.Cells + 1;
		return new Vector3( ground.X( v % w ), ground.X( v / w ), ground.Height( v % w, v / w ) );
	}

	/// <summary>The underside hangs deeper towards the middle. It uses the original ground, but always stays below a pit.</summary>
	Vector3 Under( int v )
	{
		int w = ground.Cells + 1, x = v % w, y = v / w;
		float d = inset[v], deep = MathF.Min( 560, 80 + 105 * MathF.Pow( d, .82f ) ) * (.78f + .44f * Shape.Roll( x, y, 303 ));
		float z = MathF.Min( ground.Base( x, y ) - deep, ground.Height( x, y ) - 40 );
		float At( int i, int j ) => ground.Inside( i, j ) ? inset[ground.Index( i, j )] : 0;
		var inward = d < 2 ? new Vector2( At( x + 1, y ) - At( x - 1, y ), At( x, y + 1 ) - At( x, y - 1 ) ) : Vector2.Zero;
		if ( inward.Length > .01f ) inward = inward.Normal * (d < 1 ? 26 + 30 * Shape.Roll( x, y, 71 ) : 12);
		return new Vector3( ground.X( x ) + inward.x, ground.X( y ) + inward.y, z );
	}

	public Facets Build( int chunk )
	{
		var mesh = new Facets();
		int x0 = chunk % Across * Chunk, y0 = chunk / Across * Chunk;
		var masks = new Dictionary<int, float[]>();
		float[] MaskOf( int v )
		{
			if ( masks.TryGetValue( v, out var m ) ) return m;
			var p = Top( v );
			return masks[v] = look.Coats.Select( c => c.Inside( p ) ).ToArray();
		}
		for ( int y = y0; y < Math.Min( y0 + Chunk, ground.Cells ); y++ )
			for ( int x = x0; x < Math.Min( x0 + Chunk, ground.Cells ); x++ )
			{
				int part = 0;
				foreach ( var (a, b, c) in Cell( x, y ) )
				{
					Vector3 A = Top( a ), B = Top( b ), C = Top( c );
					mesh.Contact( A, B, C );
					int shade = (int)(Shape.Roll( x * 2 + part++, y, 12 ) * 13) - 6;
					var n = Vector3.Cross( B - A, C - A ).Normal;
					Cover( mesh, new() { (A, MaskOf( a )), (B, MaskOf( b )), (C, MaskOf( c )) }, 0, n, shade );
					if ( joined == null ) continue;
					Vector3 a2 = Under( a ), b2 = Under( b ), c2 = Under( c );
					mesh.Face( a2, c2, b2, look.Cliff, shade * 2 - 20, true );
					Wall( mesh, a, b, A, B, a2, b2, shade );
					Wall( mesh, b, c, B, C, b2, c2, shade );
					Wall( mesh, c, a, C, A, c2, a2, shade );
				}
			}
		foreach ( var mark in look.Markings ) Stencil( mesh, mark, x0, y0 );
		return mesh;
	}

	void Wall( Facets mesh, int u, int v, Vector3 topU, Vector3 topV, Vector3 lowU, Vector3 lowV, int shade )
	{
		if ( joined.Contains( (v, u) ) ) return;
		Vector3 lipU = Vector3.Lerp( topU, lowU, 16 / MathF.Max( 17, topU.z - lowU.z ) ), lipV = Vector3.Lerp( topV, lowV, 16 / MathF.Max( 17, topV.z - lowV.z ) );
		mesh.Quad( lipU, lipV, topV, topU, look.Lip, shade - 6, true );
		mesh.Face( lowU, lowV, lipV, look.Cliff, shade * 2 - 4, true );
		mesh.Face( lowU, lipV, lipU, look.Cliff, shade * 2 + 6, true );
	}

	/// <summary>Split the triangle along the edge of each coat, so a road has a clean outline on a coarse grid.</summary>
	void Cover( Facets mesh, List<(Vector3 P, float[] M)> poly, int coat, Vector3 normal, int shade )
	{
		if ( poly.Count < 3 ) return;
		if ( coat < look.Coats.Length )
		{
			int inside = poly.Count( p => p.M[coat] < 0 );
			if ( inside == 0 ) { Cover( mesh, poly, coat + 1, normal, shade ); return; }
			if ( inside == poly.Count ) { Fan( mesh, poly, look.Coats[coat].Tint, normal, shade ); return; }
			var kept = new List<(Vector3, float[])>();
			var rest = new List<(Vector3, float[])>();
			for ( int i = 0; i < poly.Count; i++ )
			{
				var p = poly[i];
				var q = poly[(i + 1) % poly.Count];
				bool here = p.M[coat] < 0, there = q.M[coat] < 0;
				(here ? kept : rest).Add( p );
				if ( here == there ) continue;
				// Always measured from the inside end, so both triangles on an edge cut it at the same spot.
				var (from, to) = here ? (p, q) : (q, p);
				float t = from.M[coat] / (from.M[coat] - to.M[coat]);
				var cut = (Vector3.Lerp( from.P, to.P, t ), from.M.Select( ( m, k ) => Easing.Mix( m, to.M[k], t ) ).ToArray());
				kept.Add( cut );
				rest.Add( cut );
			}
			Fan( mesh, kept, look.Coats[coat].Tint, normal, shade );
			Cover( mesh, rest, coat + 1, normal, shade );
			return;
		}
		Fan( mesh, poly, look.Ground, normal, shade );
	}

	static void Fan( Facets mesh, List<(Vector3 P, float[] M)> poly, Func<Vector3, Vector3, Color32> tint, Vector3 normal, int shade )
	{
		var middle = Vector3.Zero;
		foreach ( var p in poly ) middle += p.P;
		var colour = tint( middle / poly.Count, normal );
		for ( int i = 1; i < poly.Count - 1; i++ )
		{
			if ( Vector3.Cross( poly[i].P - poly[0].P, poly[i + 1].P - poly[0].P ).LengthSquared < .01f ) continue;
			mesh.Face( poly[0].P, poly[i].P, poly[i + 1].P, colour, shade );
		}
	}

	/// <summary>Markings are cut at cell edges and follow the ground a finger above it.</summary>
	void Stencil( Facets mesh, Marking mark, int x0, int y0 )
	{
		float r = mark.Half.Length;
		float left = ground.X( x0 ), low = ground.X( y0 ), size = Chunk * Ground.Cell;
		if ( mark.Centre.x + r < left || mark.Centre.x - r > left + size || mark.Centre.y + r < low || mark.Centre.y - r > low + size ) return;
		var turn = Rotation.FromYaw( mark.Yaw );
		Vector3 P( float x, float y ) => new Vector3( mark.Centre.x, mark.Centre.y, 0 ) + turn * new Vector3( x * mark.Half.x, y * mark.Half.y, 0 );
		var shape = new List<Vector3> { P( -1, -1 ), P( 1, -1 ), P( 1, 1 ), P( -1, 1 ) };
		for ( int y = 0; y < Chunk; y++ )
			for ( int x = 0; x < Chunk; x++ )
			{
				if ( !ground.Solid( x0 + x, y0 + y ) ) continue;
				float cx = left + x * Ground.Cell, cy = low + y * Ground.Cell;
				if ( cx > mark.Centre.x + r || cx + Ground.Cell < mark.Centre.x - r || cy > mark.Centre.y + r || cy + Ground.Cell < mark.Centre.y - r ) continue;
				foreach ( var upper in new[] { false, true } )
				{
					// Cut to the cell and then to its half, because the two halves may tilt differently.
					var piece = Clip( shape, 1, 0, cx );
					piece = Clip( piece, -1, 0, -cx - Ground.Cell );
					piece = Clip( piece, 0, 1, cy );
					piece = Clip( piece, 0, -1, -cy - Ground.Cell );
					piece = upper ? Clip( piece, -1, 1, cy - cx ) : Clip( piece, 1, -1, cx - cy );
					for ( int i = 1; i < piece.Count - 1; i++ )
					{
						Vector3 a = Lift( piece[0] ), b = Lift( piece[i] ), c = Lift( piece[i + 1] );
						if ( Vector3.Cross( b - a, c - a ).LengthSquared > .01f ) mesh.Face( a, b, c, mark.Tint );
					}
				}
			}
		Vector3 Lift( Vector3 p ) => p.WithZ( ground.HeightAt( p ) + .4f );
	}

	static List<Vector3> Clip( List<Vector3> poly, float nx, float ny, float least )
	{
		var kept = new List<Vector3>();
		for ( int i = 0; i < poly.Count; i++ )
		{
			var p = poly[i];
			var q = poly[(i + 1) % poly.Count];
			float a = p.x * nx + p.y * ny - least, b = q.x * nx + q.y * ny - least;
			if ( a >= 0 ) kept.Add( p );
			if ( a >= 0 != b >= 0 ) kept.Add( Vector3.Lerp( p, q, a / (a - b) ) );
		}
		return kept;
	}
}
