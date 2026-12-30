namespace Overshoot;

/// <summary>Thin lines on a surface: the building grid, the brush ring and the selection box. One mesh that is
/// rewritten in place, so nothing is created while the crosshair moves.</summary>
internal sealed class Sketch
{
	const int Capacity = 3600;
	readonly GameObject go;
	readonly ModelRenderer draw;
	readonly Mesh mesh;
	readonly List<Vertex> vertices = new( Capacity );

	public Sketch( GameObject parent, string name )
	{
		go = Kit.Child( parent, name, Vector3.Zero, Rotation.Identity );
		mesh = new Mesh( Material.Load( "materials/dev/primary_white_emissive_trans.vmat" ) );
		Fill();
		mesh.CreateVertexBuffer( Capacity, vertices );
		mesh.Bounds = BBox.FromPositionAndSize( Vector3.Zero, 40000 );
		draw = go.AddComponent<ModelRenderer>();
		draw.Model = Model.Builder.AddMesh( mesh ).Create();
		draw.RenderType = ModelRenderer.ShadowRenderType.Off;
		go.Enabled = false;
	}

	void Fill()
	{
		var rest = vertices.Count > 0 ? vertices[^1] : default;
		while ( vertices.Count < Capacity ) vertices.Add( rest );
	}

	public void Begin() => vertices.Clear();

	/// <summary>A flat stroke seen from above.</summary>
	public void Line( Vector3 a, Vector3 b, float half )
	{
		if ( vertices.Count + 6 > Capacity ) return;
		var side = Vector3.Cross( Vector3.Up, b - a ).Normal * half;
		void Add( Vector3 p ) => vertices.Add( new Vertex { Position = p, Normal = Vector3.Up, Tangent = new Vector4( 1, 0, 0, 1 ), Color = new Color32( 255, 255, 255, 255 ) } );
		Add( a - side ); Add( b - side ); Add( b + side );
		Add( b + side ); Add( a + side ); Add( a - side );
	}

	public void End( Color tint )
	{
		if ( vertices.Count == 0 ) { Hide(); return; }
		Fill();
		mesh.SetVertexBufferData( vertices, 0 );
		draw.Tint = tint;
		go.Enabled = true;
	}

	public void Hide() { if ( go.IsValid() ) go.Enabled = false; }
	public bool IsValid => go.IsValid();
}
