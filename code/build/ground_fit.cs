namespace Overshoot;

internal static class GroundFit
{
	// Just inside the edge, so that a neighbouring cliff does not count.
	const float EdgeInset = 1;
	const float LevelGroundTolerance = 1, LayerTolerance = .5f, AllowedDirt = 2;

	public static float BaseHeight( Ground ground, PieceInfo info, Vector3 position, int quarter )
	{
		float lowest = float.MaxValue, highest = float.MinValue, neededBase = float.MinValue;
		int columns = (int)MathF.Round( info.Size.x / Placing.Grid ), rows = (int)MathF.Round( info.Size.y / Placing.Grid );
		for ( int i = 0; i <= columns; i++ )
			for ( int j = 0; j <= rows; j++ )
			{
				var local = new Vector3( (i / (float)columns - .5f) * (info.Size.x - EdgeInset), (j / (float)rows - .5f) * (info.Size.y - EdgeInset), 0 );
				var point = position + Placing.TurnByQuarters( local, quarter );
				if ( !ground.IsSolid( point ) || RidingHeight( info, local ) is not float ridingHeight ) continue;
				float height = ground.HeightAt( point );
				lowest = MathF.Min( lowest, height );
				highest = MathF.Max( highest, height );
				neededBase = MathF.Max( neededBase, height - ridingHeight );
			}
		bool nothingBelow = lowest > highest;
		if ( nothingBelow ) return Placing.SnapToLayer( ground.HeightAt( position ) );
		if ( highest - lowest < LevelGroundTolerance )
		{
			float layer = Placing.SnapToLayer( highest );
			return MathF.Abs( layer - highest ) < LayerTolerance ? layer : highest;
		}
		return MathF.Ceiling( (MathF.Max( neededBase, lowest ) - AllowedDirt) / Placing.Layer ) * Placing.Layer;
	}

	static float? RidingHeight( PieceInfo info, Vector3 local )
	{
		if ( info.Rise > 0 ) return (local.x / info.Size.x + .5f) * info.Rise;
		if ( info.Kind == PieceKind.BankedTurn ) return BankedTurnHeight( info, local );
		return MathF.Max( 0, info.Size.z - Placing.Layer );
	}

	static float? BankedTurnHeight( PieceInfo info, Vector3 local )
	{
		float x = local.x + info.Size.x / 2, y = info.Size.y / 2 - local.y;
		float radius = MathF.Sqrt( x * x + y * y );
		if ( radius < BankedTurn.Inner || radius > BankedTurn.Outer ) return null;
		float along = MathF.Atan2( x, y ) / (MathF.PI / 2), across = (radius - BankedTurn.Inner) / (BankedTurn.Outer - BankedTurn.Inner);
		return BankedTurn.Point( along, across ).z;
	}
}
