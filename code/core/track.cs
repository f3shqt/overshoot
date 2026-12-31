namespace Overshoot;

/// <summary>How a bank leaves the straight and level. All angles are in degrees. A positive slope climbs from the start
/// towards the end, a positive turn goes left.</summary>
public readonly record struct Bend( float StartSlope, float EndSlope, float Turn )
{
	public const float Steepest = 60, Sharpest = 90;
}

/// <summary>Where two banks can meet: a point on the foot of an end, the way the ride goes there, and how steeply.</summary>
public readonly record struct Joint( Vector3 At, float Yaw, float Slope );

/// <summary>The body of a surf bank: an upright triangle carried along a line that can climb and turn. The ride goes from
/// the start, at -Y, to the end. Like every part it is centred on X and Y with its base at Z 0.</summary>
public sealed class Track
{
	/// <summary>Finer steps ride more smoothly and cost more to draw and collide with.</summary>
	const float DegreesPerSlice = 5, ShortestSlice = 12;
	/// <summary>The inside of a turn keeps at least this radius.</summary>
	const float TightestInside = 25;

	/// <summary>The middle of the triangle's base, and which way the ride goes there.</summary>
	readonly record struct Station( Vector3 At, float Yaw )
	{
		public Vector3 Ahead => new( -MathF.Sin( Yaw * Radians ), MathF.Cos( Yaw * Radians ), 0 );
		public Vector3 Across => new( MathF.Cos( Yaw * Radians ), MathF.Sin( Yaw * Radians ), 0 );
	}

	const float Radians = MathF.PI / 180;

	readonly Station[] stations;
	readonly float crest;
	public float Length { get; }
	public float Depth { get; }
	public float Height { get; }
	public Bend Bend { get; }
	/// <summary>One side to ride, with an upright back, or two.</summary>
	public bool TwoSided { get; }
	public Vector3 Size { get; }

	public int Slices => stations.Length - 1;
	public bool Bent => Bend != default;
	public float SliceLength => Length / Slices;

	public Track( float length, float depth, float height, bool twoSided, Bend bend )
	{
		(Length, Depth, Height, TwoSided, Bend) = (length, depth, height, twoSided, bend);
		crest = twoSided ? 0 : depth / 2;
		stations = Walked( length, bend );
		var body = BBox.FromPoints( Enumerable.Range( 0, stations.Length ).SelectMany( Section ) );
		Size = body.Size;
		var origin = body.Center.WithZ( body.Mins.z );
		stations = stations.Select( s => s with { At = s.At - origin } ).ToArray();
	}

	static Station[] Walked( float length, Bend bend )
	{
		float sweep = MathF.Max( MathF.Abs( bend.EndSlope - bend.StartSlope ), MathF.Abs( bend.Turn ) );
		int slices = Math.Clamp( (int)MathF.Ceiling( sweep / DegreesPerSlice ), 1, (int)(length / ShortestSlice) );
		var line = new Station[slices + 1];
		for ( int i = 0; i < slices; i++ )
		{
			// Each step runs at the angle halfway along it, so a chain of banks bends evenly across its joints.
			float middle = (i + .5f) / slices;
			float slope = MathX.Lerp( bend.StartSlope, bend.EndSlope, middle ) * Radians;
			var step = new Station( default, bend.Turn * middle ).Ahead * MathF.Cos( slope ) + Vector3.Up * MathF.Sin( slope );
			line[i + 1] = new( line[i].At + step * (length / slices), bend.Turn * (i + 1) / slices );
		}
		return line;
	}

	/// <summary>The largest turn whose inside edge still has room, in degrees. A steep end covers little ground, so it turns tightest there.</summary>
	public static float LargestTurn( float length, float depth, Bend bend )
	{
		float steepest = MathF.Max( MathF.Abs( bend.StartSlope ), MathF.Abs( bend.EndSlope ) );
		return length * MathF.Cos( steepest * Radians ) / (depth / 2 + TightestInside) / Radians;
	}

	Vector3 On( int station, float across, float height ) => stations[station].At + stations[station].Across * across + Vector3.Up * height;

	/// <summary>Front foot, back foot and crest.</summary>
	public Vector3[] Section( int station ) => new[] { On( station, -Depth / 2, 0 ), On( station, Depth / 2, 0 ), On( station, crest, Height ) };

	public Vector3[][] Hulls() => Enumerable.Range( 0, Slices ).Select( i => Section( i ).Concat( Section( i + 1 ) ).ToArray() ).ToArray();

	/// <summary>The end or the start, at some distance across from its middle.</summary>
	public Joint JointAt( bool end, float across )
	{
		int station = end ? Slices : 0;
		return new( On( station, across, 0 ), stations[station].Yaw, end ? Bend.EndSlope : Bend.StartSlope );
	}

	/// <summary>From the start to the end as the crow flies.</summary>
	public Vector3 Reach => stations[^1].At - stations[0].At;

	float HeightAcross( float across )
	{
		float foot = across < crest ? -Depth / 2 : Depth / 2;
		return foot == crest ? Height : Height * Math.Clamp( (across - foot) / (crest - foot), 0, 1 );
	}

	/// <summary>How far along, counted in slices, and how far across a point is.</summary>
	(float Along, float Across) Locate( Vector3 point )
	{
		int slice = 0;
		float Past( int station ) => Vector3.Dot( point - stations[station].At, stations[station].Ahead );
		while ( slice < Slices - 1 && Past( slice + 1 ) > 0 ) slice++;
		float gone = Past( slice ), left = -Past( slice + 1 );
		float part = Math.Clamp( gone / MathF.Max( gone + left, .001f ), 0, 1 );
		return (slice + part, Vector3.Dot( point - Middle( slice + part ), Across( slice + part ) ));
	}

	Vector3 Between( float along, Func<Station, Vector3> what )
	{
		int slice = Math.Clamp( (int)along, 0, Slices - 1 );
		return Vector3.Lerp( what( stations[slice] ), what( stations[slice + 1] ), along - slice );
	}
	Vector3 Middle( float along ) => Between( along, s => s.At );
	Vector3 Across( float along ) => Between( along, s => s.Across ).Normal;
	Vector3 Ahead( float along ) => Between( along, s => s.Ahead ).Normal;

	/// <summary>Height of the riding surface above the base.</summary>
	public float TopAt( float x, float y )
	{
		var (along, across) = Locate( new( x, y, 0 ) );
		return Middle( along ).z + HeightAcross( across );
	}

	/// <summary>Rise over run at some distance across. The inside of a turn climbs faster than the outside.</summary>
	float Climb( float along, float across )
	{
		int slice = Math.Clamp( (int)along, 0, Slices - 1 );
		var step = On( slice + 1, across, 0 ) - On( slice, across, 0 );
		return step.z / step.WithZ( 0 ).Length;
	}

	/// <summary>The same place on this track as a point on another one, as far along and as far up, and which way the
	/// surface there faces after bending and stretching from one into the other.</summary>
	public (Vector3 At, Vector3 Normal) Matching( Track other, Vector3 point, Vector3 normal )
	{
		var (along, across) = other.Locate( point );
		float here = along / other.Slices * Slices, wider = Depth / other.Depth, taller = Height / other.Height;
		float above = point.z - other.Middle( along ).z;
		var at = Middle( here ) + Across( here ) * (across * wider) + Vector3.Up * (above * taller);

		float sideways = Vector3.Dot( normal, other.Across( along ) ) / wider, up = normal.z / taller;
		float ahead = Vector3.Dot( normal, other.Ahead( along ) ) + normal.z * other.Climb( along, across ) - up * Climb( here, across * wider );
		return (at, (Ahead( here ) * ahead + Across( here ) * sideways + Vector3.Up * up).Normal);
	}
}
