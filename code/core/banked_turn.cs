namespace Overshoot;

/// <summary>A left-hand quarter turn. Enter along +X at the -X edge, leave along +Y at the +Y edge.</summary>
public static class BankedTurn
{
	public const float Inner = 100, Outer = 400, Height = 120;
	public const int Arc = 12, Across = 4;
	const float HalfSize = Outer / 2;
	const float WallCurve = 1.6f;
	const float FlatHeight = .5f, FlatHullDepth = .5f;

	public static Vector3 Point( float shareAlong, float shareAcross )
	{
		float angle = shareAlong * MathF.PI / 2;
		float radius = Inner + (Outer - Inner) * shareAcross;
		float wallShare = Easing.SmoothStep( MathF.Min( shareAlong, 1 - shareAlong ) * 2 );
		return new( -HalfSize + radius * MathF.Sin( angle ), HalfSize - radius * MathF.Cos( angle ), Height * wallShare * MathF.Pow( shareAcross, WallCurve ) );
	}

	public static IEnumerable<(Vector3 A, Vector3 B, Vector3 C)> Faces()
	{
		for ( int i = 0; i < Arc; i++ )
			for ( int j = 0; j < Across; j++ )
			{
				var a = GridPoint( i, j );
				var b = GridPoint( i, j + 1 );
				var c = GridPoint( i + 1, j + 1 );
				var d = GridPoint( i + 1, j );
				yield return (a, b, c);
				yield return (a, c, d);
			}
	}

	static Vector3 GridPoint( int along, int across ) => Point( along / (float)Arc, across / (float)Across );

	internal static Vector3[][] Hulls() => Faces().Select( face => HullUnder( face.A, face.B, face.C ) ).ToArray();

	static Vector3[] HullUnder( Vector3 a, Vector3 b, Vector3 c )
	{
		// A flat face without depth would leave a hole in a raised turn. This depth stays inside the overlap skin.
		bool isFlat = MathF.Max( a.z, MathF.Max( b.z, c.z ) ) < FlatHeight;
		float bottom = isFlat ? -FlatHullDepth : 0;
		return new[] { a, b, c, a.WithZ( bottom ), b.WithZ( bottom ), c.WithZ( bottom ) }.Distinct().ToArray();
	}
}
