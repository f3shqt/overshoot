namespace Overshoot;

// Every machine builds the same ground from this code, so even the order of float operations matters.
internal static class Shape
{
	public const float SeaLevel = -60;
	const float ShallowsWidth = 350, ShallowsDepth = 70;

	public static float Length( float x, float y ) => MathF.Sqrt( x * x + y * y );

	public static uint Hash( int x, int y, int seed )
	{
		unchecked
		{
			uint h = (uint)x * 374761393u + (uint)y * 668265263u + (uint)seed * 2246822519u;
			h = (h ^ (h >> 13)) * 1274126177u;
			return h ^ (h >> 16);
		}
	}

	public static float ZeroToOne( int x, int y, int seed ) => (Hash( x, y, seed ) & 0xFFFF) / 65535f;

	public static float Noise( float x, float y, int seed )
	{
		int column = (int)MathF.Floor( x ), row = (int)MathF.Floor( y );
		float shareX = Easing.SmoothStep( x - column ), shareY = Easing.SmoothStep( y - row );
		float near = Easing.Mix( ZeroToOne( column, row, seed ), ZeroToOne( column + 1, row, seed ), shareX );
		float far = Easing.Mix( ZeroToOne( column, row + 1, seed ), ZeroToOne( column + 1, row + 1, seed ), shareX );
		return Easing.Mix( near, far, shareY ) * 2 - 1;
	}

	public static float SignedDistanceToBox( float x, float y, float halfX, float halfY, float cornerRadius )
	{
		float outsideX = MathF.Abs( x ) - halfX + cornerRadius, outsideY = MathF.Abs( y ) - halfY + cornerRadius;
		return Length( MathF.Max( outsideX, 0 ), MathF.Max( outsideY, 0 ) ) + MathF.Min( MathF.Max( outsideX, outsideY ), 0 ) - cornerRadius;
	}

	public static float Hill( float x, float y, float radiusX, float radiusY )
	{
		float height = MathF.Max( 0, 1 - x * x / (radiusX * radiusX) - y * y / (radiusY * radiusY) );
		return height * height;
	}

	public static float SlopeToSeaBed( float inlandHeight, float distanceOffshore, float beachWidth )
	{
		if ( distanceOffshore < 0 )
		{
			float share = Easing.SmoothStep( -beachWidth, 0, distanceOffshore ) * .55f + Math.Clamp( distanceOffshore / beachWidth + 1, 0, 1 ) * .45f;
			return Easing.Mix( inlandHeight, SeaLevel, share );
		}
		return distanceOffshore < ShallowsWidth
			? SeaLevel - distanceOffshore * .2f
			: SeaLevel - ShallowsDepth - (distanceOffshore - ShallowsWidth) * .55f;
	}
}
