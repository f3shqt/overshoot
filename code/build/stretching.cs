namespace Overshoot;

/// <summary>One side of a selection that the player pulls. The opposite side stays put.</summary>
public readonly record struct Side( int Axis, int Direction )
{
	public const int Upright = 2;
	public static readonly Side[] All = { new( 0, 1 ), new( 0, -1 ), new( 1, 1 ), new( 1, -1 ), new( Upright, 1 ) };

	public Vector3 Way => Along( Axis ) * Direction;
	public static Vector3 Along( int axis ) => new( axis == 0 ? 1 : 0, axis == 1 ? 1 : 0, axis == Upright ? 1 : 0 );

	public Vector3 MiddleOf( BBox box ) => box.Center + Way * box.Size[Axis] / 2;
	public Vector3 OppositeOf( BBox box ) => box.Center - Way * box.Size[Axis] / 2;
	public PieceSetting Setting => SettingAlong( Axis );
	static PieceSetting SettingAlong( int axis ) => axis switch { 0 => PieceSetting.Length, 1 => PieceSetting.Width, _ => PieceSetting.Height };

	/// <summary>The setting of a part that reaches the same way in the world.</summary>
	public PieceSetting SettingOf( Piece part ) => SettingAlong( Axis == Upright ? Axis : (Axis + Placing.QuarterOf( part.Rotation )) % 2 );
}

/// <summary>Making a whole selection longer, wider or higher as if it were one part, so that its parts stay joined.</summary>
public static class Stretching
{
	const float Exact = .05f;

	public static bool CanStretch( IReadOnlyList<Piece> parts ) =>
		Editing.CanHang( parts ) && parts.All( p => !p.Info.OnGrid || Placing.QuarterOf( p.Rotation ) >= 0 && p.Info.Track?.Bent != true );

	/// <summary>How far this side can go, as shares of the present size. Only those that leave every part on one of its steps.</summary>
	public static float[] Shares( IReadOnlyList<Piece> parts, Side side )
	{
		var flexible = parts.Where( p => p.Info.OnGrid && Resized( p, side, 1 ) != null ).ToArray();
		if ( flexible.Length == 0 ) return Array.Empty<float>();
		var option = flexible[0].Info.Option( side.SettingOf( flexible[0] ) );
		float now = option.Value( flexible[0].Settings );
		return Enumerable.Range( option.Fewest, option.Most - option.Fewest + 1 ).Select( steps => (option.Standard + option.Step * steps) / now )
			.Where( share => flexible.All( p => Resized( p, side, share ) != null ) ).ToArray();
	}

	/// <summary>Null when the part has no such size, or when another side would change along with it.</summary>
	static Piece? Resized( Piece part, Side side, float share )
	{
		var setting = side.SettingOf( part );
		if ( part.Info.Option( setting ) is not { } option ) return null;
		float wanted = option.Value( part.Settings ) * share;
		int steps = option.Nearest( wanted );
		var resized = part with { Settings = part.Settings.With( setting, steps ) };
		if ( MathF.Abs( option.Value( resized.Settings ) - wanted ) > Exact ) return null;
		var expected = Scaled( part.Info.Size, LocalAxis( part, side ), share );
		return (resized.Info.Size - expected).Length < Exact ? resized : null;
	}

	static int LocalAxis( Piece part, Side side ) => side.SettingOf( part ) switch { PieceSetting.Length => 0, PieceSetting.Width => 1, _ => Side.Upright };
	static Vector3 Scaled( Vector3 v, int axis, float share ) => v + Side.Along( axis ) * v[axis] * (share - 1);

	public static Change Stretched( Course course, IReadOnlyList<Piece> parts, Side side, float share )
	{
		var hosts = parts.Where( p => p.Info.OnGrid ).ToArray();
		var box = Editing.Bounds( hosts );
		var before = course.WithMounted( hosts.Select( p => p.Id ) );
		var moved = hosts.ToDictionary( p => p.Id, p => Moved( p, side, share, box ) );
		return new Change
		{
			Removed = before.ToArray(),
			Added = before.Select( p => moved.TryGetValue( p.Id, out var host ) ? host : OnStretched( p, course.Find( p.Mount ).Value, moved[p.Mount], side ) ).ToArray()
		};
	}

	/// <summary>A part that cannot change size keeps its place between the two sides, so whatever was flush stays flush.</summary>
	static Piece Moved( Piece part, Side side, float share, BBox box )
	{
		int axis = side.Axis;
		float size = Solids.Bounds( part ).Size[axis], room = box.Size[axis] - size;
		float gap = MathF.Abs( side.OppositeOf( Solids.Bounds( part ) )[axis] - side.OppositeOf( box )[axis] );
		var resized = Resized( part, side, share );
		float gapAfter = resized != null ? gap * share : room < Exact ? 0 : gap / room * (box.Size[axis] * share - size);
		// Heights are measured from the base, the other sides from the middle.
		float grown = resized == null || axis == Side.Upright ? 0 : size * (share - 1) / 2;
		return (resized ?? part) with { Position = part.Position + side.Way * (gapAfter - gap + grown) };
	}

	/// <summary>Plates keep their share of the surface, and grow with it as far as their own steps allow.</summary>
	static Piece OnStretched( Piece plate, Piece host, Piece stretched, Side side )
	{
		float share = Solids.Bounds( stretched ).Size[side.Axis] / Solids.Bounds( host ).Size[side.Axis];
		var offset = Scaled( plate.Position - host.Position, side.Axis, share );
		return Editing.Carried( Grown( plate, side, share ) with { Position = stretched.Position + offset }, host, stretched );
	}

	static Piece Grown( Piece plate, Side side, float share )
	{
		const float MostlyAlong = .7f;
		var way = side.Way;
		var setting = MathF.Abs( Vector3.Dot( plate.Rotation.Forward, way ) ) > MostlyAlong ? PieceSetting.Length : PieceSetting.Width;
		if ( side.Axis == Side.Upright || plate.Info.Option( setting ) is not { } option ) return plate;
		int steps = (int)MathF.Floor( (option.Value( plate.Settings ) * share - option.Standard) / option.Step + Exact );
		return plate with { Settings = plate.Settings.With( setting, Math.Clamp( steps, option.Fewest, option.Most ) ) };
	}
}
