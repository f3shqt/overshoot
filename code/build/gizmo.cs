namespace Overshoot;

/// <summary>One of the arrows or squares that move parts. An arrow goes along its axis, a square along the other two.</summary>
internal readonly record struct MoveHandle( int Axis, bool IsSquare )
{
	public static readonly MoveHandle[] All = { new( 0, false ), new( 1, false ), new( Side.Upright, false ), new( 0, true ), new( 1, true ), new( Side.Upright, true ) };

	Vector3 Along => Side.Along( Axis );
	public bool OnlyUpright => Axis == Side.Upright && !IsSquare;

	/// <summary>The place closest to the mouse that this handle can bring something to.</summary>
	public Vector3? Reached( Vector3 from, Ray mouse ) => IsSquare ? OnPlane( from, mouse ) : OnLine( from, mouse );

	Vector3? OnLine( Vector3 from, Ray mouse )
	{
		var apart = from - mouse.Position;
		float together = Vector3.Dot( Along, mouse.Forward ), across = 1 - together * together;
		if ( across < .001f ) return null;
		return from + Along * ((together * Vector3.Dot( mouse.Forward, apart ) - Vector3.Dot( Along, apart )) / across);
	}

	Vector3? OnPlane( Vector3 from, Ray mouse )
	{
		float approach = Vector3.Dot( mouse.Forward, Along );
		if ( MathF.Abs( approach ) < .001f ) return null;
		float distance = Vector3.Dot( from - mouse.Position, Along ) / approach;
		return distance <= 0 ? null : mouse.Position + mouse.Forward * distance;
	}
}

/// <summary>A ring that turns something round an axis.</summary>
internal readonly record struct Dial( Vector3 Middle, Vector3 Axis, float Radius, Color Tint )
{
	Vector3 Start => MathF.Abs( Axis.z ) > .99f ? Vector3.Forward : Vector3.Cross( Axis, Vector3.Up ).Normal;

	public Vector3 At( float degrees ) => Middle + Rotation.FromAxis( Axis, degrees ) * Start * Radius;

	/// <summary>Which way the mouse lies from the middle.</summary>
	public float? DegreesAt( Ray mouse )
	{
		float approach = Vector3.Dot( mouse.Forward, Axis );
		if ( MathF.Abs( approach ) < .01f ) return null;
		float distance = Vector3.Dot( Middle - mouse.Position, Axis ) / approach;
		if ( distance <= 0 ) return null;
		var way = mouse.Position + mouse.Forward * distance - Middle;
		return MathF.Atan2( Vector3.Dot( Vector3.Cross( Axis, Start ), way ), Vector3.Dot( Start, way ) ) * 180 / MathF.PI;
	}
}
