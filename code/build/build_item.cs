namespace Overshoot;

/// <summary>One thing the palette offers: a part or a ground brush. The key is also the image name.</summary>
public sealed record BuildItem( string Key, string Name, string Fact, string Group, PieceKind? Kind = null, GroundTool? Tool = null )
{
	public string Image => $"/ui/kit/{Key}.png";

	public static readonly string[] Groups = { "Structure", "Flags", "Movement", "Extras", "Ground" };
	public static IReadOnlyList<BuildItem> All { get; } = PieceInfo.All.Select( Part ).Concat( new BuildItem[]
	{
		new( "raise", "Raise", Brush, "Ground", Tool: GroundTool.Raise ),
		new( "lower", "Lower", Brush, "Ground", Tool: GroundTool.Lower ),
		new( "flatten", "Flatten", "Levels to the height you click", "Ground", Tool: GroundTool.Flatten ),
		new( "restore", "Restore", "Also brings back cleared rocks", "Ground", Tool: GroundTool.Restore )
	} ).ToArray();

	public static readonly string[] Defaults = { "boost_strip", "long_ramp", "jump_pad", "launch_pad", "block", "deck", "surf_bank", "boombox", "banked_turn" };

	public static BuildItem Find( string key ) => All.FirstOrDefault( i => i.Key == key );

	static string Brush => $"Brush {Grading.MinRadius * 2:0} to {Grading.MaxRadius * 2:0} across";
	/// <summary>How high a launch goes under normal gravity.</summary>
	static float Lift( float speed ) => MathF.Round( speed * speed / 1600 / 10 ) * 10;

	static BuildItem Part( PieceInfo p ) => new( p.Icon, p.Name, p.Kind switch
	{
		PieceKind.Block or PieceKind.HalfBlock => $"{p.Size.x:0} by {p.Size.y:0}, {p.Size.z:0} high",
		PieceKind.Deck => $"{p.Size.x:0} by {p.Size.y:0}, {p.Size.z:0} thick",
		PieceKind.Wedge or PieceKind.LongRamp => $"Climbs {p.Rise:0} over {p.Size.x:0}",
		PieceKind.SmallBank or PieceKind.SurfBank => $"{p.Rise:0} high, {p.Size.y:0} long",
		PieceKind.BankedTurn => $"Turns 90° with a {BankedTurn.Height:0} high wall",
		PieceKind.BoostStrip => $"Adds {Pads.StripGain:0} speed, up to {Pads.StripCap:0}",
		PieceKind.JumpPad => $"Throws you {Lift( Pads.JumpLift ):0} up",
		PieceKind.LaunchPad => $"At least {Pads.LaunchFloor:0} speed forward, {Lift( Pads.LaunchLift ):0} up",
		PieceKind.Rebound => $"Sends you back at {Pads.ReboundPush:0} or faster",
		PieceKind.Boombox => "Press E on it to play your library",
		PieceKind.StartFlag => "The timer starts when you leave its ring",
		PieceKind.CheckpointFlag => "You come back here after a fall",
		PieceKind.FinishFlag => "Stops the timer",
		_ => ""
	}, p.Group.ToString(), Kind: p.Kind );
}
