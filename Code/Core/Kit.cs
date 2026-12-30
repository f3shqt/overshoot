namespace Overshoot;

/// <summary>Imported models use inches, Z up and +X forward. Everything made here is local scenery.</summary>
public static class Kit
{
	public static readonly Color32 Frame = new( 53, 69, 77, 255 );
	public static readonly Color32 Steel = new( 151, 174, 180, 255 );
	public static readonly Color32 Plate = new( 120, 140, 147, 255 );
	public static readonly Color32 Marine = new( 64, 129, 116, 255 );
	public static readonly Color32 Gap = new( 43, 56, 63, 255 );
	public static readonly Color32 Rubber = new( 30, 44, 51, 255 );
	public static readonly Color32 Amber = new( 227, 159, 65, 255 );
	public static readonly Color32 Lamp = new( 255, 183, 53, 255 );
	public static readonly Color32 Ivory = new( 245, 222, 179, 255 );
	public static readonly Color32 Mint = new( 117, 255, 209, 255 );
	public static readonly Color32 Slate = new( 86, 112, 125, 255 );

	public static GameObject Child( GameObject parent, string name, Vector3 position, Rotation rotation )
	{
		var go = new GameObject( true, name ) { NetworkMode = NetworkMode.Never };
		go.SetParent( parent, false );
		go.LocalPosition = position;
		go.LocalRotation = rotation;
		return go;
	}

	public static GameObject Place( GameObject parent, string model, Vector3 position, Rotation rotation )
	{
		var go = Child( parent, model, position, rotation );
		go.AddComponent<ModelRenderer>().Model = Model.Load( $"models/factory/{model}.vmdl" );
		return go;
	}

	public static BoxCollider Contact( GameObject parent, string name, Vector3 position, Vector3 size )
	{
		var box = Child( parent, name, position, Rotation.Identity ).AddComponent<BoxCollider>();
		box.Scale = size;
		box.Static = true;
		return box;
	}

	public static GameObject Glow( GameObject parent, Vector3 where, Color color, float radius )
	{
		var go = Child( parent, "Work light", where, Rotation.Identity );
		var lamp = go.AddComponent<PointLight>();
		lamp.LightColor = color;
		lamp.Radius = radius;
		lamp.Shadows = false;
		return go;
	}
}
