namespace Overshoot;

public readonly struct Wall
{
	public static readonly Wall Floor = new( Vector3.Zero, Vector3.Forward, Vector3.Left );

	readonly Vector3 origin, right, up, outward;

	public Wall( Vector3 origin, Vector3 right, Vector3 up )
	{
		this.origin = origin;
		this.right = right.Normal;
		this.up = up.Normal;
		outward = Vector3.Cross( this.right, this.up );
	}

	public static Wall FacingForward( float distance ) => new( new( distance, 0, 0 ), Vector3.Left, Vector3.Up );
	public static Wall FacingBackward( float distance ) => new( new( -distance, 0, 0 ), Vector3.Right, Vector3.Up );
	public static Wall FacingLeft( float distance ) => new( new( 0, distance, 0 ), Vector3.Backward, Vector3.Up );
	public static Wall FacingRight( float distance ) => new( new( 0, -distance, 0 ), Vector3.Forward, Vector3.Up );

	public Vector3 At( Vector2 point ) => Sunk( point, 0 );
	public Vector3 Raised( Vector2 point, float height ) => Sunk( point, -height );
	public Vector3 Sunk( Vector2 point, float depth ) => origin + right * point.x + up * point.y - outward * depth;
}
