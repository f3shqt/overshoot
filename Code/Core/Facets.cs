namespace Overshoot;

/// <summary>Flat-shaded triangles with vertex colours, drawn by the matte island material.</summary>
public sealed class Facets
{
	public readonly List<Vertex> Vertices = new();
	public readonly List<Vector3> Positions = new();
	public readonly List<int> Indices = new();
	readonly Dictionary<Vector3, int> lookup = new();

	int Index( Vector3 p )
	{
		if ( lookup.TryGetValue( p, out int i ) ) return i;
		lookup.Add( p, Positions.Count );
		Positions.Add( p );
		return Positions.Count - 1;
	}

	public void Contact( Vector3 a, Vector3 b, Vector3 c )
	{
		Indices.Add( Index( a ) );
		Indices.Add( Index( b ) );
		Indices.Add( Index( c ) );
	}

	public static Color32 Shade( Color32 tint, int by ) => new( Channel( tint.r + by ), Channel( tint.g + by ), Channel( tint.b + by ), 255 );
	static byte Channel( int value ) => (byte)Math.Clamp( value, 0, 255 );

	public void Face( Vector3 a, Vector3 b, Vector3 c, Color32 tint, int shade = 0, bool physical = false )
	{
		var u = (b - a).Normal;
		var v = new Vertex
		{
			Normal = Vector3.Cross( b - a, c - a ).Normal,
			Tangent = new Vector4( u.x, u.y, u.z, 1 ),
			Color = Shade( tint, shade )
		};
		v.Position = a;
		Vertices.Add( v );
		v.Position = b;
		v.TexCoord0 = new Vector4( 1, 0, 0, 0 );
		Vertices.Add( v );
		v.Position = c;
		v.TexCoord0 = new Vector4( 0, 1, 0, 0 );
		Vertices.Add( v );
		if ( physical ) Contact( a, b, c );
	}

	public void Quad( Vector3 a, Vector3 b, Vector3 c, Vector3 d, Color32 tint, int shade = 0, bool physical = false )
	{
		Face( a, b, c, tint, shade, physical );
		Face( a, c, d, tint, shade, physical );
	}

	/// <summary>A vertical prism with clipped corners. The ring runs anticlockwise from above.</summary>
	public void Prism( IReadOnlyList<Vector2> ring, float low, float high, Color32 side, Color32 top, bool bottom = true )
	{
		var middle = Vector2.Zero;
		foreach ( var p in ring ) middle += p;
		middle /= ring.Count;
		for ( int i = 0; i < ring.Count; i++ )
		{
			var a = ring[i];
			var b = ring[(i + 1) % ring.Count];
			Quad( At( a, low ), At( b, low ), At( b, high ), At( a, high ), side, i % 2 == 0 ? -8 : 0 );
			Face( At( middle, high ), At( a, high ), At( b, high ), top );
			if ( bottom ) Face( At( middle, low ), At( b, low ), At( a, low ), side, -20 );
		}
		static Vector3 At( Vector2 p, float z ) => new( p.x, p.y, z );
	}

	/// <summary>The clipped rectangle used by every plate in the kit.</summary>
	public static Vector2[] Clipped( float x, float y, float dx, float dy, float cut ) => new Vector2[]
	{
		new( x - dx + cut, y - dy ), new( x + dx - cut, y - dy ), new( x + dx, y - dy + cut ), new( x + dx, y + dy - cut ),
		new( x + dx - cut, y + dy ), new( x - dx + cut, y + dy ), new( x - dx, y + dy - cut ), new( x - dx, y - dy + cut )
	};

	public void Plate( float x, float y, float dx, float dy, float cut, float low, float high, Color32 side, Color32 top ) =>
		Prism( Clipped( x, y, dx, dy, cut ), low, high, side, top );

	/// <summary>An eight-sided bolt head standing on a horizontal deck.</summary>
	public void Bolt( float x, float y, float z, float radius, float height, Color32 tint )
	{
		var ring = new Vector2[6];
		for ( int i = 0; i < 6; i++ )
			ring[i] = new Vector2( x + radius * MathF.Cos( i * MathF.Tau / 6 ), y + radius * MathF.Sin( i * MathF.Tau / 6 ) );
		Prism( ring, z, z + height, tint, tint, false );
	}

	/// <summary>A box in any orientation.</summary>
	public void Box( Transform pose, Vector3 half, Color32 tint, Color32? top = null )
	{
		Vector3 P( int x, int y, int z ) => pose.PointToWorld( new Vector3( x * half.x, y * half.y, z * half.z ) );
		Quad( P( -1, -1, 1 ), P( 1, -1, 1 ), P( 1, 1, 1 ), P( -1, 1, 1 ), top ?? tint, 4 );
		Quad( P( -1, 1, -1 ), P( 1, 1, -1 ), P( 1, -1, -1 ), P( -1, -1, -1 ), tint, -22 );
		Quad( P( -1, -1, -1 ), P( 1, -1, -1 ), P( 1, -1, 1 ), P( -1, -1, 1 ), tint, -8 );
		Quad( P( 1, 1, -1 ), P( -1, 1, -1 ), P( -1, 1, 1 ), P( 1, 1, 1 ), tint, -8 );
		Quad( P( 1, -1, -1 ), P( 1, 1, -1 ), P( 1, 1, 1 ), P( 1, -1, 1 ), tint );
		Quad( P( -1, 1, -1 ), P( -1, -1, -1 ), P( -1, -1, 1 ), P( -1, 1, 1 ), tint, -12 );
	}

	public void Box( Vector3 centre, Vector3 half, Color32 tint, Color32? top = null ) => Box( new Transform( centre ), half, tint, top );

	/// <summary>A disc or drum lying along local Y. Used for wheels and lamps.</summary>
	public void Drum( Vector3 centre, float radius, float half, int sides, Color32 rim, Color32 face, float faceRadius = 1 )
	{
		Vector3 P( int i, float y, float r ) => centre + new Vector3( r * MathF.Cos( i * MathF.Tau / sides ), y, r * MathF.Sin( i * MathF.Tau / sides ) );
		for ( int i = 0; i < sides; i++ )
		{
			int shade = i % 2 == 0 ? 0 : -9;
			Quad( P( i, half, radius ), P( i + 1, half, radius ), P( i + 1, -half, radius ), P( i, -half, radius ), rim, shade );
			foreach ( int s in new[] { -1, 1 } )
			{
				var mid = centre + Vector3.Left * (s * half);
				var a = P( i, s * half, radius * faceRadius );
				var b = P( i + 1, s * half, radius * faceRadius );
				if ( s < 0 ) Face( mid, a, b, face );
				else Face( mid, b, a, face );
				if ( faceRadius >= 1 ) continue;
				var c = P( i, s * half, radius );
				var d = P( i + 1, s * half, radius );
				if ( s < 0 ) Quad( a, c, d, b, rim, 7 );
				else Quad( b, d, c, a, rim, 7 );
			}
		}
	}

	/// <summary>Broken basalt and the distant islands.</summary>
	public void Spike( Vector3 root, Vector3 rise, Vector3 u, Vector3 v, Color32 tint, int sides )
	{
		Vector3 Point( int i )
		{
			float angle = (i % sides) * 2 * MathF.PI / sides;
			return u * MathF.Cos( angle ) + v * MathF.Sin( angle );
		}
		Vector3 Edge( int i ) => root + rise * ((i % sides) % 2 == 0 ? .7f : .53f) + Point( i ) * .67f;
		for ( int i = 0; i < sides; i++ )
		{
			var a = root + Point( i );
			var b = root + Point( i + 1 );
			var c = Edge( i + 1 );
			var d = Edge( i );
			int shade = i % 3 * 12 - 18;
			Face( a, b, c, tint, shade );
			Face( a, c, d, tint, shade + 8 );
			Face( c, root + rise, d, tint, shade + 21 );
		}
	}

	/// <summary>Constant upward normals keep sky and clouds free of lighting seams.</summary>
	public void ConstantLight()
	{
		for ( int i = 0; i < Vertices.Count; i++ )
		{
			var v = Vertices[i];
			v.Normal = Vector3.Up;
			v.Tangent = new Vector4( 1, 0, 0, 1 );
			Vertices[i] = v;
		}
	}

	public const string Matte = "materials/factory/meadow.vmat";

	public Mesh Mesh( string material = Matte )
	{
		var mesh = new Mesh( Material.Load( material ) );
		mesh.CreateVertexBuffer( Vertices.Count, Vertices );
		mesh.Bounds = BBox.FromPoints( Vertices.Select( v => v.Position ), 1 );
		return mesh;
	}
}
