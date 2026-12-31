namespace Overshoot;

/// <summary>Where a rider has to pass to hit a flag: a ring around one flag, or the gate between two partners.
/// Id is the lowest flag ID in it. A gate is as high as its taller flag says.</summary>
public readonly record struct FlagZone( int Id, PieceKind Kind, Vector3 From, Vector3 To, float RingRadius, float Height )
{
	/// <summary>How far across a ring is, and how high both kinds reach, until someone changes the flag.</summary>
	public const float StandardRing = 150, StandardHeight = 122;
	public const float GateRadius = 8;
	public const float NarrowestGate = 80, WidestGate = 1200;

	Vector3 Across => (To - From).WithZ( 0 );
	public bool Gate => Across.Length > 1;
	public Vector3 Middle => (From + To) / 2;

	public static float GateWidth( Vector3 a, Vector3 b ) => (b - a).WithZ( 0 ).Length;

	/// <summary>Both flags have to agree, so a flag that found a new partner leaves its old one with a ring.</summary>
	public static Piece? PartnerOf( Piece flag, Func<int, Piece?> find ) =>
		find( flag.Partner ) is Piece other && other.Id != flag.Id && other.Partner == flag.Id && other.Kind == flag.Kind ? other : null;

	public static FlagZone[] Of( IEnumerable<Piece> pieces, Func<int, Piece?> find ) =>
		pieces.Where( p => p.Info.Flag ).Select( flag => Around( flag, PartnerOf( flag, find ) ?? flag ) ).Distinct().ToArray();

	public static FlagZone Around( Piece a, Piece b ) => a.Id > b.Id ? Around( b, a )
		: new( a.Id, a.Kind, a.Position, b.Position, a.Value( PieceSetting.Size ) / 2, MathF.Max( a.Value( PieceSetting.Height ), b.Value( PieceSetting.Height ) ) );

	/// <summary>Swept test of an upright body whose feet travel between two points.</summary>
	public bool Touches( Vector3 feetFrom, Vector3 feetTo, float bodyRadius, float bodyHeight )
	{
		const float Stride = 8;
		int steps = Math.Max( 1, (int)MathF.Ceiling( (feetTo - feetFrom).Length / Stride ) );
		for ( int i = 0; i <= steps; i++ )
			if ( Holds( Vector3.Lerp( feetFrom, feetTo, i / (float)steps ), bodyRadius, bodyHeight ) ) return true;
		return false;
	}

	bool Holds( Vector3 feet, float bodyRadius, float bodyHeight )
	{
		float along = Gate ? Math.Clamp( Vector3.Dot( feet - From, Across ) / Across.LengthSquared, 0, 1 ) : 0;
		var nearest = Vector3.Lerp( From, To, along );
		float radius = Gate ? GateRadius : RingRadius;
		return (feet - nearest).WithZ( 0 ).Length <= radius + bodyRadius && feet.z <= nearest.z + Height && feet.z + bodyHeight >= nearest.z;
	}
}
