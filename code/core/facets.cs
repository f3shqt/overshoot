namespace Overshoot;

public sealed class Facets
{
	public const string Matte = "materials/factory/meadow.vmat";

	public readonly List<Vertex> Vertices = new();
	public readonly List<Vector3> Positions = new();
	public readonly List<int> Indices = new();
	readonly Dictionary<Vector3, int> positionIndices = new();

	public static Color32 Shade( Color32 tint, int by ) => new( ToChannel( tint.r + by ), ToChannel( tint.g + by ), ToChannel( tint.b + by ), 255 );
	static byte ToChannel( int value ) => (byte)Math.Clamp( value, 0, 255 );

	public void AddCollisionTriangle( Vector3 a, Vector3 b, Vector3 c )
	{
		Indices.Add( SharedIndex( a ) );
		Indices.Add( SharedIndex( b ) );
		Indices.Add( SharedIndex( c ) );
	}

	int SharedIndex( Vector3 position )
	{
		if ( positionIndices.TryGetValue( position, out int existing ) ) return existing;
		int added = Positions.Count;
		positionIndices.Add( position, added );
		Positions.Add( position );
		return added;
	}

	public void Face( Vector3 a, Vector3 b, Vector3 c, Color32 tint, int shade = 0, bool physical = false )
	{
		var along = (b - a).Normal;
		var vertex = new Vertex
		{
			Normal = Vector3.Cross( b - a, c - a ).Normal,
			Tangent = new Vector4( along.x, along.y, along.z, 1 ),
			Color = Shade( tint, shade )
		};
		AddCorner( vertex, a, new Vector4( 0, 0, 0, 0 ) );
		AddCorner( vertex, b, new Vector4( 1, 0, 0, 0 ) );
		AddCorner( vertex, c, new Vector4( 0, 1, 0, 0 ) );
		if ( physical ) AddCollisionTriangle( a, b, c );
	}

	void AddCorner( Vertex vertex, Vector3 position, Vector4 textureCoordinate )
	{
		vertex.Position = position;
		vertex.TexCoord0 = textureCoordinate;
		Vertices.Add( vertex );
	}

	public void Quad( Vector3 a, Vector3 b, Vector3 c, Vector3 d, Color32 tint, int shade = 0, bool physical = false )
	{
		Face( a, b, c, tint, shade, physical );
		Face( a, c, d, tint, shade, physical );
	}

	public void Prism( IReadOnlyList<Vector2> anticlockwiseRing, float low, float high, Color32 side, Color32 top, bool bottom = true )
	{
		var middle = Vector2.Zero;
		foreach ( var corner in anticlockwiseRing ) middle += corner;
		middle /= anticlockwiseRing.Count;
		for ( int i = 0; i < anticlockwiseRing.Count; i++ )
		{
			var a = anticlockwiseRing[i];
			var b = anticlockwiseRing[(i + 1) % anticlockwiseRing.Count];
			Quad( At( a, low ), At( b, low ), At( b, high ), At( a, high ), side, i % 2 == 0 ? -8 : 0 );
			Face( At( middle, high ), At( a, high ), At( b, high ), top );
			if ( bottom ) Face( At( middle, low ), At( b, low ), At( a, low ), side, -20 );
		}
		static Vector3 At( Vector2 corner, float height ) => new( corner.x, corner.y, height );
	}

	public void Plate( float x, float y, float halfLength, float halfWidth, float cut, float low, float high, Color32 side, Color32 top ) =>
		Prism( ClippedRectangle( x, y, halfLength, halfWidth, cut ), low, high, side, top );

	static Vector2[] ClippedRectangle( float x, float y, float halfLength, float halfWidth, float cut )
	{
		float left = x - halfLength, right = x + halfLength, near = y - halfWidth, far = y + halfWidth;
		return new Vector2[]
		{
			new( left + cut, near ), new( right - cut, near ), new( right, near + cut ), new( right, far - cut ),
			new( right - cut, far ), new( left + cut, far ), new( left, far - cut ), new( left, near + cut )
		};
	}

	public void Box( Transform pose, Vector3 half, Color32 tint, Color32? top = null )
	{
		Vector3 Corner( int x, int y, int z ) => pose.PointToWorld( new Vector3( x * half.x, y * half.y, z * half.z ) );
		Quad( Corner( -1, -1, 1 ), Corner( 1, -1, 1 ), Corner( 1, 1, 1 ), Corner( -1, 1, 1 ), top ?? tint, 4 );
		Quad( Corner( -1, 1, -1 ), Corner( 1, 1, -1 ), Corner( 1, -1, -1 ), Corner( -1, -1, -1 ), tint, -22 );
		Quad( Corner( -1, -1, -1 ), Corner( 1, -1, -1 ), Corner( 1, -1, 1 ), Corner( -1, -1, 1 ), tint, -8 );
		Quad( Corner( 1, 1, -1 ), Corner( -1, 1, -1 ), Corner( -1, 1, 1 ), Corner( 1, 1, 1 ), tint, -8 );
		Quad( Corner( 1, -1, -1 ), Corner( 1, 1, -1 ), Corner( 1, 1, 1 ), Corner( 1, -1, 1 ), tint );
		Quad( Corner( -1, 1, -1 ), Corner( -1, -1, -1 ), Corner( -1, -1, 1 ), Corner( -1, 1, 1 ), tint, -12 );
	}

	public void Spike( Vector3 root, Vector3 rise, Vector3 radiusU, Vector3 radiusV, Color32 tint, int sides )
	{
		var tip = root + rise;
		Vector3 Spoke( int i )
		{
			float angle = (i % sides) * 2 * MathF.PI / sides;
			return radiusU * MathF.Cos( angle ) + radiusV * MathF.Sin( angle );
		}
		Vector3 Shoulder( int i ) => root + rise * ((i % sides) % 2 == 0 ? .7f : .53f) + Spoke( i ) * .67f;
		for ( int i = 0; i < sides; i++ )
		{
			var a = root + Spoke( i );
			var b = root + Spoke( i + 1 );
			var c = Shoulder( i + 1 );
			var d = Shoulder( i );
			int shade = i % 3 * 12 - 18;
			Face( a, b, c, tint, shade );
			Face( a, c, d, tint, shade + 8 );
			Face( c, tip, d, tint, shade + 21 );
		}
	}

	public void LightEvenly()
	{
		for ( int i = 0; i < Vertices.Count; i++ )
		{
			var vertex = Vertices[i];
			vertex.Normal = Vector3.Up;
			vertex.Tangent = new Vector4( 1, 0, 0, 1 );
			Vertices[i] = vertex;
		}
	}

	public Mesh Mesh( string material = Matte )
	{
		var mesh = new Mesh( Material.Load( material ) );
		mesh.CreateVertexBuffer( Vertices.Count, Vertices );
		mesh.Bounds = BBox.FromPoints( Vertices.Select( vertex => vertex.Position ), 1 );
		return mesh;
	}
}
