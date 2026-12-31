namespace Overshoot;

public sealed record BuildItem( string Key, string Name, string Fact, string Group, PieceKind? Kind = null, GroundTool? Tool = null )
{
	public string Image => $"/ui/kit/{Key}.png";

	public static readonly string[] Groups = { "Structure", "Movement", "Extras", "Ground" };
	public static IReadOnlyList<BuildItem> All { get; } = PieceInfo.All.Select( ForPiece ).Concat( new BuildItem[]
	{
		new( "raise", "Raise", BrushFact, "Ground", Tool: GroundTool.Raise ),
		new( "lower", "Lower", BrushFact, "Ground", Tool: GroundTool.Lower ),
		new( "flatten", "Flatten", "Levels to the height you click", "Ground", Tool: GroundTool.Flatten ),
		new( "restore", "Restore", "Also brings back cleared rocks", "Ground", Tool: GroundTool.Restore )
	} ).ToArray();

	public static readonly string[] Defaults = { "boost_strip", "long_ramp", "jump_pad", "launch_pad", "block", "deck", "surf_bank", "boombox", "banked_turn" };

	public static BuildItem Find( string key ) => All.FirstOrDefault( item => item.Key == key );

	static string BrushFact => $"Brush {Grading.MinRadius * 2:0} to {Grading.MaxRadius * 2:0} across";

	static float HighestPoint( float launchSpeed ) => MathF.Round( launchSpeed * launchSpeed / (2 * MovementRules.Gravity) / 10 ) * 10;

	static BuildItem ForPiece( PieceInfo info ) => new( info.Icon, info.Name, info.Kind switch
	{
		PieceKind.Block or PieceKind.HalfBlock => $"{info.Size.x:0} by {info.Size.y:0}, {info.Size.z:0} high",
		PieceKind.Deck => $"{info.Size.x:0} by {info.Size.y:0}, {info.Size.z:0} thick",
		PieceKind.Wedge or PieceKind.LongRamp => $"Climbs {info.Rise:0} over {info.Size.x:0}",
		PieceKind.SmallBank or PieceKind.SurfBank => $"{info.Rise:0} high, {info.Size.y:0} long",
		PieceKind.BankedTurn => $"Turns 90° with a {BankedTurn.Height:0} high wall",
		PieceKind.BoostStrip => $"Adds {Pads.StripGain:0} speed, up to {Pads.StripCap:0}",
		PieceKind.JumpPad => $"Throws you {HighestPoint( Pads.JumpLift ):0} up",
		PieceKind.LaunchPad => $"At least {Pads.LaunchFloor:0} speed forward, {HighestPoint( Pads.LaunchLift ):0} up",
		PieceKind.Rebound => $"Sends you back at {Pads.ReboundPush:0} or faster",
		PieceKind.Boombox => "Press E on it to play your library",
		_ => ""
	}, info.Group.ToString(), Kind: info.Kind );
}
