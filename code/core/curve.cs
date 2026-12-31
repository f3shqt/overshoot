namespace Overshoot;

/// <summary>A ramp that starts level and steepens along a circle, with an optional ledge behind its lip.
/// X runs from the middle of the part, like everything in local space.</summary>
public readonly record struct Curve( float Radius, float EndDegrees, float Width, float Ledge, int Segments )
{
	/// <summary>A quarter of a circle, with room to stand on top.</summary>
	public static Curve QuarterPipe( float width, float rise ) => new( Radius: rise, EndDegrees: 90, width, Ledge: 50, Segments: 12 );
	/// <summary>The angle and radius that make the run twice the rise.</summary>
	public static Curve Kicker( float width, float rise ) => new( Radius: rise * 2.5f, EndDegrees: 53.130102f, width, Ledge: 0, Segments: 8 );

	float EndAngle => EndDegrees * MathF.PI / 180;
	public float Run => Radius * MathF.Sin( EndAngle );
	public float Rise => Radius * (1 - MathF.Cos( EndAngle ));
	public Vector3 Size => new( Run + Ledge, Width, Rise );
	public float Chord => 2 * Radius * MathF.Sin( EndAngle / 2 / Segments );

	/// <summary>X and height of the riding surface at a segment's corner.</summary>
	public Vector2 Corner( int i )
	{
		float angle = EndAngle * i / Segments;
		return new( Radius * MathF.Sin( angle ) - Size.x / 2, Radius * (1 - MathF.Cos( angle )) );
	}

	public float HeightAt( float x )
	{
		float along = x + Size.x / 2;
		return along >= Run ? Rise : Radius - MathF.Sqrt( Radius * Radius - along * along );
	}

	/// <summary>One upright slice under every segment, and one under the ledge.</summary>
	public Vector3[][] Hulls()
	{
		var curve = this;
		var slices = Enumerable.Range( 0, Segments ).Select( i => Slice( curve.Corner( i ), curve.Corner( i + 1 ), curve.Width / 2 ) );
		var lip = Corner( Segments );
		if ( Ledge > 0 ) slices = slices.Append( Slice( lip, new( Size.x / 2, lip.y ), Width / 2 ) );
		return slices.ToArray();
	}

	static Vector3[] Slice( Vector2 from, Vector2 to, float y )
	{
		var points = new List<Vector3>();
		foreach ( float side in new[] { -y, y } )
		{
			points.Add( new( from.x, side, 0 ) );
			points.Add( new( to.x, side, 0 ) );
			points.Add( new( to.x, side, to.y ) );
			if ( from.y > 0 ) points.Add( new( from.x, side, from.y ) );
		}
		return points.ToArray();
	}
}
