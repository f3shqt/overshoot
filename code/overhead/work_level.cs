namespace Overshoot;

public static class WorkLevel
{
	public static readonly float? OnTheGround = null;
	const float LayerEdgeTolerance = .001f;

	public static float NearestLayer( float height ) => MathF.Round( height / Placing.Layer ) * Placing.Layer;

	public static float? Move( float? level, float groundHeight, int layers, float ceiling )
	{
		if ( layers == 0 ) return level;
		float groundLayer = MathF.Floor( groundHeight / Placing.Layer + LayerEdgeTolerance ) * Placing.Layer;
		float start = level is float current ? NearestLayer( current ) : groundLayer;
		if ( layers > 0 ) start = MathF.Max( start, groundLayer );
		float target = start + layers * Placing.Layer;
		return target <= groundLayer ? OnTheGround : MathF.Min( target, MathF.Floor( ceiling / Placing.Layer ) * Placing.Layer );
	}
}
