namespace Overshoot;

internal static class Sea
{
	const float SheetRadius = 36000, OpenWaterDepth = 1000;
	const float SurfReach = 40, SurfClearance = .7f;

	static readonly (float Depth, Vector3 Tint)[] TintByDepth =
	{
		(-20, new( 134, 216, 182 )), (12, new( 118, 206, 176 )), (45, new( 82, 190, 172 )), (90, new( 58, 170, 168 )),
		(200, new( 48, 148, 162 )), (420, new( 42, 126, 152 ))
	};
	static readonly Color32 HorizonTint = new( 40, 116, 146, 255 );

	static Color32 TintAt( float depth )
	{
		for ( int i = 1; i < TintByDepth.Length; i++ )
		{
			var (shallowDepth, shallowTint) = TintByDepth[i - 1];
			var (deepDepth, deepTint) = TintByDepth[i];
			if ( depth < deepDepth ) return Paint.Opaque( Vector3.Lerp( shallowTint, deepTint, Math.Clamp( (depth - shallowDepth) / (deepDepth - shallowDepth), 0, 1 ) ) );
		}
		return Paint.Opaque( TintByDepth[^1].Tint );
	}

	public static Facets Water( Ground ground, float level )
	{
		var mesh = new Facets();
		AddWaterOverGround( mesh, ground, level );
		AddWaterToHorizon( mesh, ground.Extent, level );
		mesh.LightEvenly();
		return mesh;
	}

	// The sheet also runs under the land, so a pit dug below sea level floods.
	static void AddWaterOverGround( Facets mesh, Ground ground, float level )
	{
		const int groundCellsPerQuad = 2;
		Vector3 Point( int x, int y ) => new( ground.PositionOf( x * groundCellsPerQuad ), ground.PositionOf( y * groundCellsPerQuad ), level );
		Color32 Tint( int x, int y ) => TintAt( level - ground.BaseHeight( x * groundCellsPerQuad, y * groundCellsPerQuad ) + 14 * Shape.Noise( x * .31f, y * .31f, 23 ) );

		int quadsAcross = ground.Cells / groundCellsPerQuad;
		for ( int y = 0; y < quadsAcross; y++ )
			for ( int x = 0; x < quadsAcross; x++ )
				mesh.GradientQuad(
					Point( x, y ), Point( x + 1, y ), Point( x + 1, y + 1 ), Point( x, y + 1 ),
					Tint( x, y ), Tint( x + 1, y ), Tint( x + 1, y + 1 ), Tint( x, y + 1 ),
					(int)(Shape.ZeroToOne( x, y, 9 ) * 7) - 3 );
	}

	static void AddWaterToHorizon( Facets mesh, float groundExtent, float level )
	{
		var ringScales = new[] { 1f, 1.5f, 2.4f, SheetRadius / groundExtent };
		for ( int ring = 0; ring < ringScales.Length - 1; ring++ )
		{
			float inner = ringScales[ring], outer = ringScales[ring + 1];
			var innerTint = ring == 0 ? TintAt( OpenWaterDepth ) : HorizonTint;
			for ( int side = 0; side < 4; side++ )
			{
				var turn = Rotation.FromYaw( side * 90 );
				Vector3 Point( int quarter, float scale ) => turn * (new Vector3( 1, quarter / 4f, 0 ) * groundExtent * scale) + Vector3.Up * level;
				for ( int i = -4; i < 4; i++ )
					mesh.GradientQuad( Point( i, inner ), Point( i, outer ), Point( i + 1, outer ), Point( i + 1, inner ), innerTint, HorizonTint, HorizonTint, innerTint );
			}
		}
	}

	public static Facets Surf( Ground ground, float level )
	{
		Color32 foam = new( 204, 224, 206, 255 ), ripple = new( 132, 204, 184, 255 );
		var mesh = new Facets();
		for ( int y = 0; y < ground.Cells; y++ )
			for ( int x = 0; x < ground.Cells; x++ )
			{
				if ( !IsAtWaterline( ground, x, y, level ) ) continue;
				foreach ( var triangle in CellTriangles( ground, x, y ) )
				{
					AddDepthBand( mesh, triangle, level, p => level + 1 - p.z, p => 6 + 5 * Shape.Noise( p.x / 170, p.y / 170, 61 ), foam );
					AddDepthBand( mesh, triangle, level, p => level - 19 - p.z, p => 6 * Shape.Noise( p.x / 260, p.y / 260, 62 ), ripple );
				}
			}
		mesh.LightEvenly();
		return mesh;
	}

	static bool IsAtWaterline( Ground ground, int x, int y, float level )
	{
		float southWest = ground.Height( x, y ), southEast = ground.Height( x + 1, y ), northWest = ground.Height( x, y + 1 ), northEast = ground.Height( x + 1, y + 1 );
		float lowest = MathF.Min( MathF.Min( southWest, southEast ), MathF.Min( northWest, northEast ) );
		float highest = MathF.Max( MathF.Max( southWest, southEast ), MathF.Max( northWest, northEast ) );
		return lowest <= level && highest >= level - SurfReach;
	}

	static Vector3[][] CellTriangles( Ground ground, int x, int y )
	{
		Vector3 Corner( int dx, int dy ) => new( ground.PositionOf( x + dx ), ground.PositionOf( y + dy ), ground.Height( x + dx, y + dy ) );
		Vector3 southWest = Corner( 0, 0 ), southEast = Corner( 1, 0 ), northWest = Corner( 0, 1 ), northEast = Corner( 1, 1 );
		return new[] { new[] { southWest, southEast, northEast }, new[] { southWest, northEast, northWest } };
	}

	static void AddDepthBand( Facets mesh, Vector3[] triangle, float level, Func<Vector3, float> depthAt, Func<Vector3, float> bandWidthAt, Color32 tint )
	{
		var submerged = Polygon.ClipToPositive( triangle, depthAt );
		var band = Polygon.ClipToPositive( submerged, point => bandWidthAt( point ) - depthAt( point ) );
		var onWater = band.Select( point => point.WithZ( level + SurfClearance ) ).ToArray();
		foreach ( var (a, b, c) in Polygon.Triangles( onWater ) )
			if ( Vector3.Cross( b - a, c - a ).z > .5f ) mesh.Face( a, b, c, tint );
	}

	public static Facets Clouds( float level )
	{
		var mesh = new Facets();
		AddCloudSheet( mesh, level, 400, 0, 31 );
		AddCloudSheet( mesh, level, 1600, 7, 23 );
		mesh.LightEvenly();
		return mesh;
	}

	static void AddCloudSheet( Facets mesh, float level, float cellSize, int holeHalfWidth, int halfWidth )
	{
		bool IsInHole( int x, int y ) => x >= -holeHalfWidth && x < holeHalfWidth && y >= -holeHalfWidth && y < holeHalfWidth;
		Vector3 Point( int x, int y )
		{
			bool isOnSeam = Math.Abs( x ) == holeHalfWidth || Math.Abs( y ) == holeHalfWidth || Math.Abs( x ) == halfWidth || Math.Abs( y ) == halfWidth;
			float WanderOffGrid( int seed ) => isOnSeam ? 0 : .3f * (Shape.ZeroToOne( x, y, seed ) - .5f);
			float worldX = (x + WanderOffGrid( 31 )) * cellSize, worldY = (y + WanderOffGrid( 32 )) * cellSize;
			return new Vector3( worldX, worldY, CloudHeight( worldX, worldY, level ) );
		}

		for ( int y = -halfWidth; y < halfWidth; y++ )
			for ( int x = -halfWidth; x < halfWidth; x++ )
			{
				if ( IsInHole( x, y ) ) continue;
				Vector3 southWest = Point( x, y ), southEast = Point( x + 1, y ), northEast = Point( x + 1, y + 1 ), northWest = Point( x, y + 1 );
				AddCloudFace( mesh, level, southWest, southEast, northEast );
				AddCloudFace( mesh, level, southWest, northEast, northWest );
			}
	}

	static float CloudHeight( float x, float y, float level )
	{
		float billow = 1 - MathF.Abs( Shape.Noise( x / 1500, y / 1500, 7 ) ), detail = 1 - MathF.Abs( Shape.Noise( x / 620, y / 620, 8 ) );
		return level - 420 + 270 * billow * billow + 150 * detail * detail;
	}

	static void AddCloudFace( Facets mesh, float level, Vector3 a, Vector3 b, Vector3 c )
	{
		Vector3 shaded = new( 136, 168, 190 ), sunlit = new( 222, 210, 188 );
		var normal = Vector3.Cross( b - a, c - a ).Normal;
		float light = Math.Clamp( .5f + ((a.z + b.z + c.z) / 3 - level + 230) / 420 + (normal.x * -.5f + normal.y * .6f) * .5f, 0, 1 );
		mesh.Face( a, b, c, Paint.Opaque( Vector3.Lerp( shaded, sunlit, light ) ) );
	}
}
