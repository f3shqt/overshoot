namespace Overshoot;

internal sealed class SurfaceLines
{
	const int VertexCapacity = 3600, VerticesPerLine = 6;
	const float BoundsSize = 40000;

	readonly GameObject lines;
	readonly ModelRenderer renderer;
	readonly Mesh mesh;
	readonly List<Vertex> vertices = new( VertexCapacity );

	public bool IsValid => lines.IsValid();

	public SurfaceLines( GameObject parent, string name )
	{
		lines = Kit.Child( parent, name, Vector3.Zero, Rotation.Identity );
		mesh = new Mesh( Material.Load( "materials/dev/primary_white_emissive_trans.vmat" ) );
		PadToCapacity();
		mesh.CreateVertexBuffer( VertexCapacity, vertices );
		mesh.Bounds = BBox.FromPositionAndSize( Vector3.Zero, BoundsSize );
		renderer = lines.AddComponent<ModelRenderer>();
		renderer.Model = Model.Builder.AddMesh( mesh ).Create();
		renderer.RenderType = ModelRenderer.ShadowRenderType.Off;
		lines.Enabled = false;
	}

	public void Begin() => vertices.Clear();

	public void Line( Vector3 from, Vector3 to, float halfWidth )
	{
		if ( vertices.Count + VerticesPerLine > VertexCapacity ) return;
		var side = Vector3.Cross( Vector3.Up, to - from ).Normal * halfWidth;
		AddTriangle( from - side, to - side, to + side );
		AddTriangle( to + side, from + side, from - side );
	}

	public void End( Color tint )
	{
		if ( vertices.Count == 0 )
		{
			Hide();
			return;
		}
		PadToCapacity();
		mesh.SetVertexBufferData( vertices, 0 );
		renderer.Tint = tint;
		lines.Enabled = true;
	}

	public void Hide()
	{
		if ( lines.IsValid() ) lines.Enabled = false;
	}

	void AddTriangle( Vector3 a, Vector3 b, Vector3 c )
	{
		AddCorner( a );
		AddCorner( b );
		AddCorner( c );
	}

	void AddCorner( Vector3 position ) =>
		vertices.Add( new Vertex { Position = position, Normal = Vector3.Up, Tangent = new Vector4( 1, 0, 0, 1 ), Color = new Color32( 255, 255, 255, 255 ) } );

	void PadToCapacity()
	{
		var invisible = vertices.Count > 0 ? vertices[^1] : default;
		while ( vertices.Count < VertexCapacity ) vertices.Add( invisible );
	}

	// Doubling steps, so a mesh is not rewritten for every bit of zoom.
	public static float WidthScaleFor( float distanceRatio ) => MathF.Pow( 2, MathF.Round( MathF.Log2( distanceRatio ) ) );
}
