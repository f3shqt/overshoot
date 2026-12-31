namespace Overshoot;

/// <summary>One thing the menus offer: a part, the remote or a ground brush. The key is also the image name.</summary>
public sealed record BuildItem( string Key, string Name, string Fact, string Group, PieceKind? Kind = null, GroundTool? Tool = null )
{
	public string Image => $"/ui/kit/{Key}.png";

	public const string Tools = "Tools", Remote = "remote";
	public static readonly string[] Groups = Enum.GetNames<PieceGroup>().Append( Tools ).ToArray();
	public static IReadOnlyList<BuildItem> All { get; } = PieceInfo.All.Select( Part ).Concat( new BuildItem[]
	{
		new( Remote, "Remote", "Changes, moves and deletes parts", Tools ),
		new( "raise", "Raise", Brush, Tools, Tool: GroundTool.Raise ),
		new( "lower", "Lower", Brush, Tools, Tool: GroundTool.Lower ),
		new( "flatten", "Flatten", "Levels to the height you click", Tools, Tool: GroundTool.Flatten ),
		new( "restore", "Restore", "Also brings back cleared rocks", Tools, Tool: GroundTool.Restore )
	} ).ToArray();

	public static readonly string[] Defaults = { Remote, "boost_strip", "long_ramp", "jump_pad", "launch_pad", "block", "deck", "surf_bank", "boombox" };

	public static BuildItem Find( string key ) => All.FirstOrDefault( i => i.Key == key );
	public static BuildItem Of( PieceKind kind ) => Find( PieceInfo.Of( kind ).Icon );

	public static IEnumerable<BuildItem> In( string group ) => All.Where( i => i.Group == group );

	static string Brush => $"Brush {Grading.MinRadius * 2:0} to {Grading.MaxRadius * 2:0} across";

	static BuildItem Part( PieceInfo p ) => new( p.Icon, p.Name, p.Kind switch
	{
		PieceKind.Block or PieceKind.HalfBlock => $"{p.Size.x:0} by {p.Size.y:0}, {p.Size.z:0} high",
		PieceKind.Deck or PieceKind.SmallDeck => $"{p.Size.x:0} by {p.Size.y:0}, {p.Size.z:0} thick",
		PieceKind.Wedge or PieceKind.LongRamp => $"Climbs {p.Rise:0} over {p.Size.x:0}",
		PieceKind.SmallBank or PieceKind.SurfBank => $"{p.Size.z:0} high, {p.Size.y:0} long, and it can curve",
		PieceKind.SurfRamp => $"Two sides to surf, {p.Size.z:0} high, and it can curve",
		PieceKind.Kicker => $"Curves up {p.Rise:0} over {p.Size.x:0}",
		PieceKind.QuarterPipe => $"Curves straight up to {p.Rise:0}, with a ledge",
		PieceKind.CornerRamp => "Joins two long ramps round a corner",
		PieceKind.Wall => $"{p.Size.x:0} long, {p.Size.z:0} high",
		PieceKind.Pillar => $"Holds a deck {p.Size.z:0} up",
		PieceKind.Beam => $"{p.Size.x:0} long and {p.Size.y:0} wide, to balance on",
		PieceKind.BoostStrip => $"Adds {Pads.StripGain:0} speed, up to {Pads.StripCap:0}",
		PieceKind.BoostStripAnyWay => $"Adds {Pads.StripGain:0} speed whichever way you go",
		PieceKind.JumpPad => $"Throws you {Pads.JumpHeight:0} up",
		PieceKind.LaunchPad => $"At least {Pads.LaunchFloor:0} speed forward, {Pads.LaunchHeight:0} up",
		PieceKind.LaunchPadAnyWay => $"At least {Pads.LaunchFloor:0} speed whichever way you go, {Pads.LaunchHeight:0} up",
		PieceKind.Rebound => $"Sends you back at {Pads.ReboundPush:0} or faster",
		PieceKind.Boombox => "Press E on it to play your library",
		PieceKind.StartFlag => "The timer starts when you leave its ring",
		PieceKind.CheckpointFlag => "You come back here after a fall",
		PieceKind.FinishFlag => "Stops the timer",
		PieceKind.ResetZone => "Sends riders back to their last checkpoint. Only seen from overhead",
		_ => ""
	}, p.Group.ToString(), Kind: p.Kind );
}
