namespace Overshoot;

/// <summary>Parts that a player can turn into each other in the edit panel.</summary>
public sealed record PieceFamily( string Name, IReadOnlyList<PieceKind> Kinds )
{
	static readonly PieceFamily[] mixed =
	{
		Whole( "Block", PieceGroup.Blocks ),
		Whole( "Ramp", PieceGroup.Ramps ),
		Whole( "Bank", PieceGroup.Banks ),
		new( "Boost strip", new[] { PieceKind.BoostStrip, PieceKind.BoostStripAnyWay } ),
		new( "Launch pad", new[] { PieceKind.JumpPad, PieceKind.LaunchPad, PieceKind.LaunchPadAnyWay } )
	};

	static readonly Dictionary<PieceKind, PieceFamily> byKind = PieceInfo.All.ToDictionary( info => info.Kind, FamilyFor );

	public static PieceFamily Of( PieceKind kind ) => byKind[kind];

	static PieceFamily FamilyFor( PieceInfo info ) =>
		mixed.FirstOrDefault( f => f.Kinds.Contains( info.Kind ) ) ?? new( info.Name, new[] { info.Kind } );

	static PieceFamily Whole( string name, PieceGroup group ) => new( name, PieceInfo.All.Where( i => i.Group == group ).Select( i => i.Kind ).ToArray() );
}
