namespace Overshoot;

// Colours are sRGB. The island shader reads them back as linear.
internal static class Paint
{
	const float DampSandHeight = 14;

	static readonly Vector3 Turf = new( 98, 152, 100 ), Fern = new( 78, 134, 98 ), Pasture = new( 126, 168, 98 ),
		Dry = new( 160, 172, 92 ), Slate = new( 112, 130, 142 ), DeepSlate = new( 82, 102, 116 );
	static readonly Color32 DrySand = new( 186, 152, 101, 255 ), DampSand = new( 164, 134, 94, 255 );
	public static readonly Color32 Clay = new( 184, 134, 82, 255 ), Paving = new( 126, 134, 132, 255 ), Ivory = new( 208, 197, 167, 255 );

	public static Color32 Opaque( Vector3 colour ) =>
		new( (byte)Math.Clamp( colour.x, 0, 255 ), (byte)Math.Clamp( colour.y, 0, 255 ), (byte)Math.Clamp( colour.z, 0, 255 ), 255 );

	public static Color32 Meadow( Vector3 position, Vector3 normal )
	{
		float field = Shape.Noise( position.x / 900, position.y / 900, 411 ) * .7f + Shape.Noise( position.x / 260, position.y / 260, 57 ) * .5f;
		bool isRock = normal.z + field * .03f < .84f;
		if ( isRock ) return Opaque( Vector3.Lerp( Slate, DeepSlate, Easing.SmoothStep( .8f, .45f, normal.z ) ) );
		var grass = Vector3.Lerp( Turf, field < 0 ? Fern : Pasture, MathF.Min( 1, MathF.Abs( field ) * 1.3f ) );
		return Opaque( Vector3.Lerp( grass, Dry, Easing.SmoothStep( .992f, .93f, normal.z ) * .85f ) );
	}

	public static Color32 Sand( Vector3 position, Vector3 normal ) =>
		position.z < Shape.SeaLevel + DampSandHeight ? DampSand : DrySand;

	public static Color32 Slabs( Vector3 position, Color32 tint, int slabSize = 400 )
	{
		int column = (int)MathF.Floor( position.x / slabSize ), row = (int)MathF.Floor( position.y / slabSize );
		int checker = (column + row) % 2 == 0 ? 3 : -3;
		return Facets.Shade( tint, (int)(Shape.ZeroToOne( column, row, 88 ) * 14) - 7 + checker );
	}
}
