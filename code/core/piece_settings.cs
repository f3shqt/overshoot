namespace Overshoot;

/// <summary>What a player can change about a part. The order is saved.</summary>
public enum PieceSetting : byte { Size, Length, Width, Speed, Throw, Height, Turn, EndRise, StartRise }

/// <summary>Steps away from standard, one signed byte per setting. A part that nobody changed is all zeros.</summary>
public readonly record struct PieceSettings( ulong Packed )
{
	const int Bits = 8;
	const ulong Mask = byte.MaxValue;
	static readonly ulong shaping = MaskOf( PieceSetting.Size ) | MaskOf( PieceSetting.Length ) | MaskOf( PieceSetting.Width ) | MaskOf( PieceSetting.Height )
		| MaskOf( PieceSetting.Turn ) | MaskOf( PieceSetting.EndRise ) | MaskOf( PieceSetting.StartRise );

	/// <summary>All eight bytes are taken. No part has both of these, so they share one.</summary>
	static PieceSetting SlotOf( PieceSetting setting ) => setting == PieceSetting.StartRise ? PieceSetting.Size : setting;
	static int Shift( PieceSetting setting ) => Bits * (int)SlotOf( setting );
	static ulong MaskOf( PieceSetting setting ) => Mask << Shift( setting );

	/// <summary>The generated text would follow <see cref="Shape"/> into itself for ever.</summary>
	public override string ToString() => $"{Packed:x}";

	public int this[PieceSetting setting] => (sbyte)(Packed >> Shift( setting ) & Mask);

	public PieceSettings With( PieceSetting setting, int steps ) =>
		new( Packed & ~MaskOf( setting ) | (ulong)(byte)(sbyte)steps << Shift( setting ) );

	/// <summary>The same sides without any bend.</summary>
	public PieceSettings Straight => With( PieceSetting.Turn, 0 ).With( PieceSetting.EndRise, 0 ).With( PieceSetting.StartRise, 0 );

	/// <summary>Only what changes how a part looks and collides.</summary>
	public PieceSettings Shape => new( Packed & shaping );
}

/// <summary>One slider: its standard value and how far it goes either way, in steps.</summary>
public sealed record PieceOption( PieceSetting Setting, string Name, float Standard, float Step, int Fewest, int Most )
{
	/// <summary>A side that can be anything from <paramref name="shortest"/> to <paramref name="longest"/>.</summary>
	public static PieceOption Side( PieceSetting setting, string name, float standard, float step, float shortest, float longest ) =>
		new( setting, name, standard, step, (int)MathF.Round( (shortest - standard) / step ), (int)MathF.Round( (longest - standard) / step ) );

	/// <summary>Something that goes as far one way as the other.</summary>
	public static PieceOption Angle( PieceSetting setting, string name, float step, float most ) => Side( setting, name, 0, step, -most, most );

	public bool IsAngle => Bends( Setting );
	public static bool Bends( PieceSetting setting ) => setting is PieceSetting.Turn or PieceSetting.EndRise or PieceSetting.StartRise;
	public float Value( PieceSettings settings ) => Standard + Step * settings[Setting];
	public int Nearest( float value ) => Math.Clamp( (int)MathF.Round( (value - Standard) / Step ), Fewest, Most );
	/// <summary>Where a slider stands, 0 to 1, and back again.</summary>
	public float PartFor( PieceSettings settings ) => (settings[Setting] - Fewest) / (float)(Most - Fewest);
	public int StepsAt( float part ) => Fewest + (int)MathF.Round( part * (Most - Fewest) );
	public bool Allows( int steps ) => steps >= Fewest && steps <= Most;
}
