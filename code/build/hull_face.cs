namespace Overshoot;

public sealed class HullFace
{
	const float MinCornerSpreadSquared = 1e-4f;
	const float FlushTolerance = .02f, CornerOnFaceTolerance = .03f;
	const float SameDirectionCosine = .9999f;

	static readonly Dictionary<PieceKind, HullFace[][]> facesByHull = new();

	public Vector3 Normal { get; init; }
	public float Offset { get; init; }
	public Vector3[] Corners { get; init; }

	public (float Low, float High) SpanAlong( Vector3 axis )
	{
		float low = float.MaxValue, high = float.MinValue;
		foreach ( var corner in Corners )
		{
			float position = Vector3.Dot( corner, axis );
			low = MathF.Min( low, position );
			high = MathF.Max( high, position );
		}
		return (low, high);
	}

	public static HullFace[][] ByHull( PieceKind kind )
	{
		if ( facesByHull.TryGetValue( kind, out var known ) ) return known;
		return facesByHull[kind] = PieceInfo.Of( kind ).Hulls.Select( FacesOf ).ToArray();
	}

	static HullFace[] FacesOf( Vector3[] hull )
	{
		var faces = new List<HullFace>();
		for ( int i = 0; i < hull.Length; i++ )
			for ( int j = i + 1; j < hull.Length; j++ )
				for ( int k = j + 1; k < hull.Length; k++ )
				{
					if ( FaceThrough( hull, hull[i], hull[j], hull[k] ) is not HullFace face ) continue;
					bool alreadyFound = faces.Any( other => Vector3.Dot( other.Normal, face.Normal ) > SameDirectionCosine );
					if ( !alreadyFound ) faces.Add( face );
				}
		return faces.ToArray();
	}

	static HullFace FaceThrough( Vector3[] hull, Vector3 a, Vector3 b, Vector3 c )
	{
		var cross = Vector3.Cross( b - a, c - a );
		if ( cross.LengthSquared < MinCornerSpreadSquared ) return null;
		var normal = cross.Normal;
		float offset = Vector3.Dot( normal, a );
		bool hasCornerAbove = hull.Any( corner => Vector3.Dot( normal, corner ) - offset > FlushTolerance );
		bool hasCornerBelow = hull.Any( corner => Vector3.Dot( normal, corner ) - offset < -FlushTolerance );
		bool cutsThroughHull = hasCornerAbove && hasCornerBelow;
		if ( cutsThroughHull ) return null;
		var outward = hasCornerAbove ? -normal : normal;
		float outwardOffset = hasCornerAbove ? -offset : offset;
		var corners = hull.Where( corner => MathF.Abs( Vector3.Dot( outward, corner ) - outwardOffset ) < CornerOnFaceTolerance ).ToArray();
		return new HullFace { Normal = outward, Offset = outwardOffset, Corners = corners };
	}
}
