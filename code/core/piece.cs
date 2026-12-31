namespace Overshoot;

public enum PieceKind : byte
{
	Block, HalfBlock, Wedge, LongRamp, Deck, SmallBank, SurfBank,
	// 7 and 13 were parts that no longer exist. Old saves still contain them.
	BoostStrip = 8, JumpPad, LaunchPad, Rebound, Boombox,
	StartFlag = 14, CheckpointFlag, FinishFlag,
	BoostStripAnyWay, LaunchPadAnyWay,
	QuarterPipe, Kicker, CornerRamp, SmallDeck, Wall, Pillar, Beam,
	SurfRamp, ResetZone
}

public enum PieceGroup { Blocks, Banks, Ramps, Movement, Flags, Extras }

/// <summary>One placed part. The origin is the centre of the base (or of the contact face for a mounted
/// part). +X is forward and uphill, +Z is out of the surface. Mount is the part it is fixed to, 0 for ground.
/// Two flags that name each other as Partner form a gate.
/// This record is the whole saved and networked state of a part.</summary>
public readonly record struct Piece( int Id, PieceKind Kind, Vector3 Position, Rotation Rotation, int Mount = 0, int Partner = 0, PieceSettings Settings = default )
{
	public PieceInfo Info => PieceInfo.Of( Kind, Settings );
	public float Value( PieceSetting setting ) => Info.Option( setting ).Value( Settings );
	public Transform Pose => new( Position, Rotation );
	public bool Finite => Position.IsFinite && float.IsFinite( Rotation.x + Rotation.y + Rotation.z + Rotation.w );
}

/// <summary>Catalogue entry, one for every kind and every size of it. Hulls are convex, in local space, and are used
/// for collision, overlap and previews.</summary>
public sealed class PieceInfo
{
	public PieceKind Kind { get; init; }
	public string Name { get; init; }
	public string Icon { get; init; }
	public PieceGroup Group { get; init; }
	/// <summary>Bounds in inches. The base is at Z 0 and X/Y are centred.</summary>
	public Vector3 Size { get; init; }
	/// <summary>Mounts to any face, at any angle. Never blocks movement. Triggers on contact.</summary>
	public bool Pad { get; init; }
	/// <summary>Stands on a surface instead of snapping to the building grid.</summary>
	public bool Prop { get; init; }
	/// <summary>Empty space that does something to riders. Nothing collides with it, and it is only drawn from overhead.</summary>
	public bool Zone { get; init; }
	public bool Structure => !Pad && !Prop && !Zone;
	/// <summary>Snaps to the building grid and turns in quarters.</summary>
	public bool OnGrid => Structure || Zone;
	public bool Flag => Kind is PieceKind.StartFlag or PieceKind.CheckpointFlag or PieceKind.FinishFlag;
	/// <summary>Riders collide with it.</summary>
	public bool Blocks => Structure || Prop && !Flag;
	/// <summary>It works the same whichever way it faces.</summary>
	public bool Directionless => Group == PieceGroup.Blocks || Kind is PieceKind.JumpPad or PieceKind.BoostStripAnyWay or PieceKind.LaunchPadAnyWay;
	/// <summary>Null when the part is drawn by <see cref="PieceShapes"/>.</summary>
	public string ImportedModel { get; init; }
	/// <summary>Rises along +X. Zero for level parts.</summary>
	public float Rise { get; init; }
	/// <summary>The profile of a ramp that is not straight.</summary>
	public Curve? Curve { get; init; }
	/// <summary>The line that a bank follows.</summary>
	public Track Track { get; init; }
	/// <summary>A bank whose sides do not all lie on the grid.</summary>
	public bool Freeform => Track is { } track && (track.Bent || track.TwoSided);
	public Vector3[][] Hulls { get; init; }
	public IReadOnlyList<PieceOption> Options { get; init; } = Array.Empty<PieceOption>();
	/// <summary>The same entry with other sides, and along another line if it is a bank.</summary>
	Func<Vector3, Bend, PieceInfo> WithShape { get; init; }

	public static IReadOnlyList<PieceInfo> All { get; } = Catalogue();
	static readonly Dictionary<PieceKind, PieceInfo> byKind = All.ToDictionary( info => info.Kind );
	static readonly Dictionary<(PieceKind, PieceSettings), PieceInfo> resized = new();
	public static PieceInfo Of( PieceKind kind ) => byKind[kind];

	public static PieceInfo Of( PieceKind kind, PieceSettings settings )
	{
		var standard = byKind[kind];
		var shape = settings.Shape;
		if ( shape == default ) return standard;
		if ( resized.TryGetValue( (kind, shape), out var info ) ) return info;
		return resized[(kind, shape)] = standard.Resized( shape );
	}

	public static bool Known( PieceKind kind ) => byKind.ContainsKey( kind );

	public PieceOption Option( PieceSetting setting ) => Options.FirstOrDefault( o => o.Setting == setting );

	/// <summary>Every setting is one this part has, and within its range.</summary>
	public bool Accepts( PieceSettings settings ) => Settled( settings ) == settings;

	/// <summary>The closest settings that this part can have.</summary>
	public PieceSettings Settled( PieceSettings settings )
	{
		var result = default(PieceSettings);
		foreach ( var option in Options ) result = result.With( option.Setting, Math.Clamp( settings[option.Setting], option.Fewest, option.Most ) );
		if ( Option( PieceSetting.Turn ) is not { } turn ) return result;
		float Side( PieceSetting setting ) => Option( setting ).Value( result );
		int most = (int)(Track.LargestTurn( Side( PieceSetting.Width ), Side( PieceSetting.Length ), BendOf( result ) ) / turn.Step);
		return result.With( PieceSetting.Turn, Math.Clamp( result[PieceSetting.Turn], -most, most ) );
	}

	/// <summary>These settings as close as this part can get. Whatever was standard stays standard.</summary>
	public PieceSettings Converted( PieceInfo from, PieceSettings settings )
	{
		var result = default(PieceSettings);
		foreach ( var option in Options )
			if ( from.Option( option.Setting ) is { } old && settings[old.Setting] != 0 )
				result = result.With( option.Setting, option.Nearest( old.Value( settings ) ) );
		return Settled( result );
	}

	/// <summary>Height of the riding surface above the base.</summary>
	public float TopAt( float x, float y )
	{
		if ( Curve is Curve curve ) return curve.HeightAt( x );
		if ( Track != null ) return Track.TopAt( x, y );
		float along = x / Size.x + .5f;
		if ( Kind == PieceKind.CornerRamp ) return Size.z * MathF.Min( along, y / Size.y + .5f );
		return Rise > 0 ? Rise * along : Size.z;
	}

	PieceInfo Resized( PieceSettings shape )
	{
		float Side( PieceOption option, float standard ) => option?.Value( shape ) ?? standard;
		var square = Option( PieceSetting.Size );
		var size = new Vector3( Side( Option( PieceSetting.Length ) ?? square, Size.x ), Side( Option( PieceSetting.Width ) ?? square, Size.y ), Side( Option( PieceSetting.Height ), Size.z ) );
		return WithShape( size, BendOf( shape ) );
	}

	/// <summary>Both ends are set by how far they curve up, so the ride comes down from a start that does.</summary>
	Bend BendOf( PieceSettings settings )
	{
		float Angle( PieceSetting setting ) => Option( setting )?.Value( settings ) ?? 0;
		return new( -Angle( PieceSetting.StartRise ), Angle( PieceSetting.EndRise ), Angle( PieceSetting.Turn ) );
	}

	static PieceInfo[] Catalogue() => new[]
	{
		Solid( PieceKind.Block, "Block", "block", new( 50, 50, 50 ), Length( 50 ), Width( 50 ), Height( 50 ) ),
		Solid( PieceKind.HalfBlock, "Half block", "half_block", new( 50, 50, 25 ), Length( 50 ), Width( 50 ), Height( 25 ) ),
		Solid( PieceKind.SmallDeck, "Small deck", "small_deck", new( 100, 100, 25 ), Length( 100 ), Width( 100 ), Height( 25 ) ),
		Solid( PieceKind.Deck, "Deck", "deck", new( 200, 200, 25 ), Length( 200 ), Width( 200 ), Height( 25 ) ),
		Solid( PieceKind.Wall, "Wall", "wall", new( 200, 25, 100 ), Length( 200 ), Height( 100, lowest: 50 ) ),
		Solid( PieceKind.Pillar, "Pillar", "pillar", new( 50, 50, 200 ), Height( 200, lowest: 75 ) ),
		Solid( PieceKind.Beam, "Beam", "beam", new( 200, 25, 25 ), Length( 200 ) ),
		Ramp( PieceKind.Wedge, "Wedge", "wedge", new( 50, 50, 25 ), Length( 50 ), Width( 50 ), Height( 25 ) ),
		Ramp( PieceKind.LongRamp, "Long ramp", "long_ramp", new( 150, 100, 75 ), Length( 150 ), Width( 100 ), Height( 75 ) ),
		Curved( PieceKind.Kicker, "Kicker", "kicker", Overshoot.Curve.Kicker, 100, 50, Width( 100 ), Height( 50 ) ),
		Curved( PieceKind.QuarterPipe, "Quarter pipe", "quarter_pipe", Overshoot.Curve.QuarterPipe, 200, 150, Width( 200, narrowest: 100 ),
			PieceOption.Side( PieceSetting.Height, "Height", 150, Placing.Grid, 100, Tallest ) ),
		CornerRamp( 150, 75, PieceOption.Side( PieceSetting.Size, "Size", 150, Placing.Grid, Placing.Grid, Longest ), Height( 75 ) ),
		Bank( PieceKind.SmallBank, "Small bank", "small_bank", new( 100, 200, 125 ), twoSided: false, deepest: Tallest ),
		Bank( PieceKind.SurfBank, "Surf bank", "surf_bank", new( 200, 400, 250 ), twoSided: false, deepest: Tallest ),
		Bank( PieceKind.SurfRamp, "Surf ramp", "surf_ramp", new( 300, 400, 200 ), twoSided: true, deepest: Longest ),
		Strip( PieceKind.BoostStrip, "Boost strip", "boost_strip" ),
		Strip( PieceKind.BoostStripAnyWay, "Any way strip", "boost_strip_any_way" ),
		SquarePad( PieceKind.JumpPad, "Jump pad", "jump_pad", new PieceOption( PieceSetting.Throw, "Height", Pads.JumpHeight, 20, -10, 38 ) ),
		SquarePad( PieceKind.LaunchPad, "Launch pad", "launch_pad", PushSpeed, PushHeight ),
		SquarePad( PieceKind.LaunchPadAnyWay, "Any way pad", "launch_pad_any_way", PushSpeed, PushHeight ),
		Plate( PieceKind.Rebound, "Rebound plate", "rebound", new( 100, 100, PlateHeight ) ),
		new() { Kind = PieceKind.Boombox, Name = "Boombox", Icon = "boombox", Group = PieceGroup.Extras, Prop = true,
			ImportedModel = "models/factory/boombox.vmdl", Size = new( 16, 30, 19 ), Hulls = new[] { Box( 16, 30, 19 ) } },
		Flagpole( PieceKind.StartFlag, "Start flag", "start_flag" ),
		Flagpole( PieceKind.CheckpointFlag, "Checkpoint flag", "checkpoint_flag" ),
		Flagpole( PieceKind.FinishFlag, "Finish flag", "finish_flag" ),
		ResetZone( new( 800, 800, 25 ), ZoneSide( PieceSetting.Length, "Length" ), ZoneSide( PieceSetting.Width, "Width" ) )
	};

	const float Longest = 800, Tallest = 400;
	static PieceOption Length( float standard ) => PieceOption.Side( PieceSetting.Length, "Length", standard, Placing.Grid, Placing.Grid, Longest );
	static PieceOption Width( float standard, float narrowest = Placing.Grid ) => PieceOption.Side( PieceSetting.Width, "Width", standard, Placing.Grid, narrowest, Longest );
	static PieceOption Height( float standard, float lowest = Placing.Layer ) => PieceOption.Side( PieceSetting.Height, "Height", standard, Placing.Layer, lowest, Tallest );

	static PieceInfo Solid( PieceKind kind, string name, string icon, Vector3 size, params PieceOption[] options ) => new()
	{
		Kind = kind, Name = name, Icon = icon, Group = PieceGroup.Blocks, Size = size, Hulls = new[] { Box( size.x, size.y, size.z ) },
		Options = options, WithShape = ( other, _ ) => Solid( kind, name, icon, other, options )
	};

	static PieceInfo Ramp( PieceKind kind, string name, string icon, Vector3 size, params PieceOption[] options )
	{
		float a = size.x / 2, b = size.y / 2, z = size.z;
		return new()
		{
			Kind = kind, Name = name, Icon = icon, Group = PieceGroup.Ramps, Size = size, Rise = z,
			Hulls = new[] { new Vector3[] { new( -a, -b, 0 ), new( a, -b, 0 ), new( a, b, 0 ), new( -a, b, 0 ), new( a, -b, z ), new( a, b, z ) } },
			Options = options, WithShape = ( other, _ ) => Ramp( kind, name, icon, other, options )
		};
	}

	/// <summary>Riders go along a bank, not up it, so its length runs across the climb.</summary>
	static PieceInfo Bank( PieceKind kind, string name, string icon, Vector3 size, bool twoSided, float deepest ) => Bank( kind, name, icon, size, twoSided, default, new[]
	{
		PieceOption.Side( PieceSetting.Width, "Length", size.y, Placing.Grid, Placing.Grid, Longest ),
		PieceOption.Side( PieceSetting.Length, "Depth", size.x, Placing.Grid, Placing.Grid, deepest ),
		Height( size.z, lowest: Placing.Grid ),
		PieceOption.Angle( PieceSetting.EndRise, "End", 5, Bend.Steepest ),
		PieceOption.Angle( PieceSetting.StartRise, "Start", 5, Bend.Steepest ),
		PieceOption.Angle( PieceSetting.Turn, "Turn", 15, Bend.Sharpest )
	} );

	static PieceInfo Bank( PieceKind kind, string name, string icon, Vector3 size, bool twoSided, Bend bend, PieceOption[] options )
	{
		var track = new Track( size.y, size.x, size.z, twoSided, bend );
		return new()
		{
			Kind = kind, Name = name, Icon = icon, Group = PieceGroup.Banks, Size = track.Size, Rise = twoSided || track.Bent ? 0 : size.z, Track = track, Hulls = track.Hulls(),
			Options = options, WithShape = ( other, line ) => Bank( kind, name, icon, other, twoSided, line, options )
		};
	}

	/// <summary>A curve's length follows from its height.</summary>
	static PieceInfo Curved( PieceKind kind, string name, string icon, Func<float, float, Curve> shape, float width, float rise, params PieceOption[] options )
	{
		var curve = shape( width, rise );
		return new()
		{
			Kind = kind, Name = name, Icon = icon, Group = PieceGroup.Ramps, Size = curve.Size, Rise = curve.Rise, Curve = curve, Hulls = curve.Hulls(),
			Options = options, WithShape = ( other, _ ) => Curved( kind, name, icon, shape, other.y, other.z, options )
		};
	}

	/// <summary>It climbs along +X and +Y to one high corner, so two ramps can meet round an outside corner.</summary>
	static PieceInfo CornerRamp( float side, float height, params PieceOption[] options )
	{
		float half = side / 2;
		return new()
		{
			Kind = PieceKind.CornerRamp, Name = "Corner ramp", Icon = "corner_ramp", Group = PieceGroup.Ramps, Size = new( side, side, height ),
			Hulls = new[] { new Vector3[] { new( -half, -half, 0 ), new( half, -half, 0 ), new( half, half, 0 ), new( -half, half, 0 ), new( half, half, height ) } },
			Options = options, WithShape = ( other, _ ) => CornerRamp( other.x, other.z, options )
		};
	}

	static PieceOption PushSpeed => new( PieceSetting.Speed, "Speed", Pads.LaunchFloor, 50, -8, 26 );
	static PieceOption PushHeight => new( PieceSetting.Throw, "Height", Pads.LaunchHeight, 8, -8, 116 );

	static PieceInfo Strip( PieceKind kind, string name, string icon ) => Plate( kind, name, icon, new( 100, 60, PlateHeight ),
		new PieceOption( PieceSetting.Length, "Length", 100, 50, -1, 8 ),
		new PieceOption( PieceSetting.Width, "Width", 60, 20, -1, 7 ),
		new PieceOption( PieceSetting.Speed, "Speed", Pads.StripGain, 20, -10, 28 ) );

	static PieceInfo SquarePad( PieceKind kind, string name, string icon, params PieceOption[] strength ) =>
		Plate( kind, name, icon, new( 60, 60, PlateHeight ), strength.Prepend( new PieceOption( PieceSetting.Size, "Size", 60, 20, -1, 7 ) ).ToArray() );

	const float PlateHeight = 4;

	static PieceInfo Plate( PieceKind kind, string name, string icon, Vector3 size, params PieceOption[] options ) => new()
	{
		Kind = kind, Name = name, Icon = icon, Group = PieceGroup.Movement, Pad = true, Size = size, Hulls = new[] { Box( size.x, size.y, size.z ) },
		Options = options, WithShape = ( other, _ ) => Plate( kind, name, icon, other, options )
	};

	/// <summary>The settings are about the space round the pole. The pole itself is always the same.</summary>
	static PieceInfo Flagpole( PieceKind kind, string name, string icon ) => new()
	{
		Kind = kind, Name = name, Icon = icon, Group = PieceGroup.Flags, Prop = true, Size = new( 34, 34, 129 ), Hulls = new[] { Box( 34, 34, 129 ) },
		Options = new[]
		{
			PieceOption.Side( PieceSetting.Size, "Ring", FlagZone.StandardRing, 50, 100, 1000 ),
			PieceOption.Side( PieceSetting.Height, "Height", FlagZone.StandardHeight, 50, FlagZone.StandardHeight, 1022 )
		},
		WithShape = ( _, _ ) => Flagpole( kind, name, icon )
	};

	static PieceOption ZoneSide( PieceSetting setting, string name ) => PieceOption.Side( setting, name, 800, Placing.ZoneGrid, Placing.ZoneGrid, 8000 );

	static PieceInfo ResetZone( Vector3 size, params PieceOption[] options ) => new()
	{
		Kind = PieceKind.ResetZone, Name = "Reset zone", Icon = "reset_zone", Group = PieceGroup.Flags, Zone = true, Size = size, Hulls = new[] { Box( size.x, size.y, size.z ) },
		Options = options, WithShape = ( other, _ ) => ResetZone( other, options )
	};

	static Vector3[] Box( float x, float y, float z )
	{
		x /= 2;
		y /= 2;
		return new Vector3[] { new( -x, -y, 0 ), new( x, -y, 0 ), new( x, y, 0 ), new( -x, y, 0 ), new( -x, -y, z ), new( x, -y, z ), new( x, y, z ), new( -x, y, z ) };
	}
}
