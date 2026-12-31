namespace Overshoot;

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

	public static GameObject Child( GameObject parent, string name, Vector3 position, Rotation rotation )
	{
		var child = new GameObject( true, name ) { NetworkMode = NetworkMode.Never };
		child.SetParent( parent, false );
		child.LocalPosition = position;
		child.LocalRotation = rotation;
		return child;
	}

	public static GameObject Place( GameObject parent, string model, Vector3 position, Rotation rotation )
	{
		var child = Child( parent, model, position, rotation );
		child.AddComponent<ModelRenderer>().Model = Model.Load( $"models/factory/{model}.vmdl" );
		return child;
	}

	public static BoxCollider Contact( GameObject parent, string name, Vector3 position, Vector3 size )
	{
		var box = Child( parent, name, position, Rotation.Identity ).AddComponent<BoxCollider>();
		box.Scale = size;
		box.Static = true;
		return box;
	}

	public static GameObject Glow( GameObject parent, Vector3 position, Color color, float radius )
	{
		var child = Child( parent, "Work light", position, Rotation.Identity );
		var light = child.AddComponent<PointLight>();
		light.LightColor = color;
		light.Radius = radius;
		light.Shadows = false;
		return child;
	}
}
