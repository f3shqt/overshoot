namespace Overshoot;

/// <summary>Collects flat convex faces and turns them into <see cref="Facets"/>. Corners that touch the middle of a
/// neighbour's edge are stitched in, so painted panels never show pinholes at a distance.</summary>
public sealed class Shell
{
	readonly record struct Sheeted( Vector3[] Ring, Color32 Tint );
	readonly List<Sheeted> faces = new();

	/// <summary>A convex face, anticlockwise from the outside.</summary>
	public void Add( Color32 tint, params Vector3[] ring ) => faces.Add( new( ring, tint ) );

	public static Vector3 NormalOf( IReadOnlyList<Vector3> ring )
	{
		var sum = Vector3.Zero;
		for ( int i = 1; i + 1 < ring.Count; i++ ) sum += Vector3.Cross( ring[i] - ring[0], ring[i + 1] - ring[0] );
		return sum.Normal;
	}

	/// <summary>A few hundredths of an inch thick after welding. The neighbours close up over it.</summary>
	static bool Hairline( Vector3[] ring )
	{
		float area = 0, reach = 0;
		for ( int i = 1; i < ring.Length; i++ )
		{
			reach = MathF.Max( reach, (ring[i] - ring[0]).Length );
			if ( i > 1 ) area += Vector3.Cross( ring[i - 1] - ring[0], ring[i] - ring[0] ).Length / 2;
		}
		return area < .03f * reach;
	}

	public Facets Finish()
	{
		var skin = new Facets();
		var known = new Dictionary<(int, int, int), Vector3>();
		static int Key( float v ) => (int)MathF.Floor( v * 16 );
		// Corners closer than a fiftieth of an inch are one corner, also across a cell border.
		Vector3 Weld( Vector3 p )
		{
			const float near = .02f;
			for ( int x = Key( p.x - near ); x <= Key( p.x + near ); x++ )
				for ( int y = Key( p.y - near ); y <= Key( p.y + near ); y++ )
					for ( int z = Key( p.z - near ); z <= Key( p.z + near ); z++ )
						if ( known.TryGetValue( (x, y, z), out var old ) && (old - p).LengthSquared < near * near ) return old;
			known[(Key( p.x ), Key( p.y ), Key( p.z ))] = p;
			return p;
		}
		foreach ( var face in faces )
			for ( int i = 0; i < face.Ring.Length; i++ ) face.Ring[i] = Weld( face.Ring[i] );
		var points = known.Values.Distinct().OrderBy( p => p.x ).ToArray();
		var xs = points.Select( p => p.x ).ToArray();

		var ring = new List<Vector3>();
		var on = new List<(float T, Vector3 P)>();
		foreach ( var face in faces )
		{
			var normal = NormalOf( face.Ring );
			if ( normal.LengthSquared < .5f || Hairline( face.Ring ) ) continue;
			ring.Clear();
			bool stitched = false;
			for ( int i = 0; i < face.Ring.Length; i++ )
			{
				var a = face.Ring[i];
				var b = face.Ring[(i + 1) % face.Ring.Length];
				float length = (b - a).Length;
				if ( length < .004f ) continue;
				ring.Add( a );
				var way = (b - a) / length;
				float left = MathF.Min( a.x, b.x ) - .02f, right = MathF.Max( a.x, b.x ) + .02f;
				int at = Array.BinarySearch( xs, left );
				on.Clear();
				for ( int k = at < 0 ? ~at : at; k < xs.Length && xs[k] <= right; k++ )
				{
					var d = points[k] - a;
					float t = Vector3.Dot( d, way );
					if ( t > .02f && t < length - .02f && (d - way * t).LengthSquared < .0002f ) on.Add( (t, points[k]) );
				}
				if ( on.Count == 0 ) continue;
				stitched = true;
				ring.AddRange( on.OrderBy( o => o.T ).Select( o => o.P ) );
			}
			if ( ring.Count < 3 ) continue;
			// A corner that is almost straight would leave a sliver in a corner fan. A centre fan has none.
			for ( int i = 0; i < ring.Count && !stitched; i++ )
			{
				Vector3 a = ring[i], b = ring[(i + 1) % ring.Count], c = ring[(i + 2) % ring.Count];
				stitched = ring.Count > 3 && Vector3.Cross( b - a, c - a ).Length < .05f * (c - a).Length;
			}
			if ( !stitched )
			{
				for ( int i = 1; i + 1 < ring.Count; i++ ) Face( ring[0], ring[i], ring[i + 1] );
				continue;
			}
			var middle = Vector3.Zero;
			foreach ( var p in face.Ring ) middle += p / face.Ring.Length;
			for ( int i = 0; i < ring.Count; i++ ) Face( middle, ring[i], ring[(i + 1) % ring.Count] );

			void Face( Vector3 a, Vector3 b, Vector3 c )
			{
				// Thinner than a hundredth of an inch: nothing to see, and its facing is only rounding.
				float reach = MathF.Max( (b - a).Length, (c - a).Length );
				if ( Vector3.Cross( b - a, c - a ).Length < MathF.Max( .002f, .01f * reach ) ) return;
				skin.Face( a, b, c, face.Tint );
				// Every triangle of one flat panel shares its normal exactly.
				for ( int i = skin.Vertices.Count - 3; i < skin.Vertices.Count; i++ ) skin.Vertices[i] = skin.Vertices[i] with { Normal = normal };
			}
		}
		return skin;
	}
}

/// <summary>A flat panel that is painted, not stacked: every new shape replaces what lies under it, so no two
/// colours ever share a plane. Coordinates are inches on the panel.</summary>
public sealed class Sheet
{
	readonly record struct Cell( Vector2[] Ring, Color32 Tint, int Facet );
	List<Cell> cells = new();

	public Sheet() { }
	public Sheet( Color32 tint, params Vector2[] outline ) => Add( tint, outline );

	/// <summary>New material. The facet number is handed back to the mapping in <see cref="Emit(Shell, Func{int, Vector2, Vector3})"/>.</summary>
	public void Add( Color32 tint, Vector2[] ring, int facet = 0 ) => cells.Add( new( Turned( ring ), tint, facet ) );

	/// <summary>Recolour a convex shape.</summary>
	public void Paint( Color32 tint, params Vector2[] shape ) => Stamp( tint, shape );
	/// <summary>Cut a convex hole.</summary>
	public void Hole( params Vector2[] shape ) => Stamp( null, shape );
	public void Rect( Color32 tint, float x0, float y0, float x1, float y1 ) =>
		Stamp( tint, new Vector2[] { new( x0, y0 ), new( x1, y0 ), new( x1, y1 ), new( x0, y1 ) } );

	/// <summary>An arrow stroke pointing along +X. The arms start at <paramref name="x"/> and the point leads by <paramref name="tip"/>.
	/// A negative tip and width point it the other way.</summary>
	public void Chevron( Color32 tint, float x, float width, float tip, float half, float y = 0 )
	{
		foreach ( int s in new[] { -1, 1 } )
			Stamp( tint, new Vector2[] { new( x, y + s * half ), new( x + tip, y ), new( x + tip + width, y ), new( x + width, y + s * half ) } );
	}

	/// <summary>A strip of the given width inside the line from a to b, with the panel on its left.</summary>
	public void Edge( Color32 tint, Vector2 a, Vector2 b, float width )
	{
		var way = (b - a).Normal;
		var side = new Vector2( -way.y, way.x ) * width;
		Stamp( tint, new[] { a - way * 500, b + way * 500, b + way * 500 + side, a - way * 500 + side } );
	}

	void Stamp( Color32? tint, Vector2[] shape )
	{
		shape = Turned( shape );
		var next = new List<Cell>( cells.Count + 8 );
		var spare = new List<Vector2[]>();
		foreach ( var cell in cells )
		{
			spare.Clear();
			var rest = cell.Ring;
			for ( int i = 0; i < shape.Length && rest != null; i++ )
			{
				var a = shape[i];
				var way = (shape[(i + 1) % shape.Length] - a).Normal;
				var n = new Vector2( way.y, -way.x );
				var (inside, outside) = Split( rest, n, Vector2.Dot( n, a ) );
				if ( outside != null ) spare.Add( outside );
				rest = inside;
			}
			if ( rest == null )
			{
				next.Add( cell );
				continue;
			}
			foreach ( var ring in spare ) next.Add( cell with { Ring = ring } );
			if ( tint.HasValue ) next.Add( cell with { Ring = rest, Tint = tint.Value } );
		}
		cells = next;
	}

	public void Emit( Shell shell, Func<Vector2, Vector3> map ) => Emit( shell, ( _, p ) => map( p ) );
	public void Emit( Shell shell, Func<int, Vector2, Vector3> map )
	{
		foreach ( var cell in cells ) shell.Add( cell.Tint, cell.Ring.Select( p => map( cell.Facet, p ) ).ToArray() );
	}

	// ---- Convex polygons on a plane ----

	public static float Area( IReadOnlyList<Vector2> ring )
	{
		float sum = 0;
		for ( int i = 0; i < ring.Count; i++ )
		{
			var a = ring[i];
			var b = ring[(i + 1) % ring.Count];
			sum += a.x * b.y - a.y * b.x;
		}
		return sum / 2;
	}

	static Vector2[] Turned( Vector2[] ring ) => Area( ring ) < 0 ? ring.Reverse().ToArray() : ring.ToArray();

	/// <summary>Cut by a line. The inside has n·p below d. Either half is null when nothing worth drawing is left of it.</summary>
	public static (Vector2[] Inside, Vector2[] Outside) Split( Vector2[] ring, Vector2 n, float d )
	{
		const float on = .02f;
		var side = ring.Select( p => Vector2.Dot( n, p ) - d ).ToArray();
		if ( side.All( s => s <= on ) ) return (ring, null);
		if ( side.All( s => s >= -on ) ) return (null, ring);
		var inside = new List<Vector2>();
		var outside = new List<Vector2>();
		for ( int i = 0; i < ring.Length; i++ )
		{
			int j = (i + 1) % ring.Length;
			if ( side[i] <= on ) inside.Add( ring[i] );
			if ( side[i] >= -on ) outside.Add( ring[i] );
			if ( (side[i] > on && side[j] < -on) || (side[i] < -on && side[j] > on) )
			{
				var p = ring[i] + (ring[j] - ring[i]) * (side[i] / (side[i] - side[j]));
				p = new Vector2( MathF.Round( p.x * 256 ) / 256, MathF.Round( p.y * 256 ) / 256 );
				inside.Add( p );
				outside.Add( p );
			}
		}
		// A hairline offcut is given to its neighbour instead of leaving a crack.
		static bool Sliver( List<Vector2> p ) => p.Count < 3 || Area( p ) < .08f * MathF.Max( p.Max( q => q.x ) - p.Min( q => q.x ), p.Max( q => q.y ) - p.Min( q => q.y ) );
		if ( Sliver( outside ) ) return (ring, null);
		if ( Sliver( inside ) ) return (null, ring);
		return (inside.ToArray(), outside.ToArray());
	}

	/// <summary>Clip every corner by about the same visible amount, however sharp it is.</summary>
	public static Vector2[] Clipped( Vector2[] ring, float cut )
	{
		var result = new List<Vector2>();
		for ( int i = 0; i < ring.Length; i++ )
		{
			var p = ring[i];
			var a = ring[(i + ring.Length - 1) % ring.Length] - p;
			var b = ring[(i + 1) % ring.Length] - p;
			float half = MathF.Acos( Math.Clamp( Vector2.Dot( a.Normal, b.Normal ), -1, 1 ) ) / 2;
			float back = MathF.Min( cut * .707f / MathF.Max( .2f, MathF.Sin( half ) ), .38f * MathF.Min( a.Length, b.Length ) );
			result.Add( p + a.Normal * back );
			result.Add( p + b.Normal * back );
		}
		return result.ToArray();
	}

	/// <summary>The same corners moved inwards. Null when an edge would vanish.</summary>
	public static Vector2[] Shrunk( Vector2[] ring, float by )
	{
		var result = new Vector2[ring.Length];
		for ( int i = 0; i < ring.Length; i++ )
		{
			var a = (ring[i] - ring[(i + ring.Length - 1) % ring.Length]).Normal;
			var b = (ring[(i + 1) % ring.Length] - ring[i]).Normal;
			var na = new Vector2( -a.y, a.x );
			var nb = new Vector2( -b.y, b.x );
			float turn = 1 + Vector2.Dot( na, nb );
			if ( turn < .02f ) return null;
			result[i] = ring[i] + (na + nb) * (by / turn);
		}
		for ( int i = 0; i < ring.Length; i++ )
		{
			int j = (i + 1) % ring.Length;
			if ( Vector2.Dot( result[j] - result[i], ring[j] - ring[i] ) <= .05f ) return null;
		}
		return result;
	}
}

/// <summary>A flat face of a part. U runs right and V runs up as seen from outside, depth goes into the part.</summary>
public readonly struct Wall
{
	public readonly Vector3 Origin, Right, Up, Normal;
	public Wall( Vector3 origin, Vector3 right, Vector3 up )
	{
		Origin = origin;
		Right = right.Normal;
		Up = up.Normal;
		Normal = Vector3.Cross( Right, Up );
	}
	public Vector3 At( Vector2 p, float depth = 0 ) => Origin + Right * p.x + Up * p.y - Normal * depth;
}
