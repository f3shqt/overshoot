namespace Overshoot;

/// <summary>AAC Low Complexity, ISO/IEC 14496-3 section 4, mixed down to mono. High Efficiency files play too, but
/// only the part they share with Low Complexity, so they lose their highest frequencies.</summary>
internal sealed class RadioAac : RadioPacketReader
{
	const int LowComplexity = 2, Replication = 5, ParametricStereo = 29, LongForm = 31, CustomRate = 15;
	enum Masking { None, PerBand, All, Reserved }

	readonly int rateIndex;
	readonly List<RadioAacChannel> channels = new();
	readonly RadioAacSynthesis synthesis = new();
	readonly bool[] mask = new bool[RadioAacChannel.MaxGroupedBands];
	readonly float[] mix = new float[RadioAacChannel.Frame];
	readonly short[] mono = new short[RadioAacChannel.Frame];
	uint noise = 1;

	internal RadioAac( RadioPackets packets ) : base( packets )
	{
		var setup = new RadioBits( packets.Setup, 0, packets.Setup.Length );
		int kind = ReadKind( setup );
		(rateIndex, Rate) = ReadRate( setup );
		setup.Skip( 4 );
		if ( kind is Replication or ParametricStereo )
		{
			ReadRate( setup );
			kind = ReadKind( setup );
		}
		bool shortFrames = setup.Flag();
		if ( kind != LowComplexity || shortFrames ) throw Invalid();
	}

	static int ReadKind( RadioBits setup )
	{
		int kind = setup.Get( 5 );
		return kind == LongForm ? 32 + setup.Get( 6 ) : kind;
	}

	static (int Index, int Rate) ReadRate( RadioBits setup )
	{
		int index = setup.Get( 4 );
		var known = RadioAacTables.Rates;
		if ( index < known.Length ) return (index, known[index]);
		if ( index != CustomRate ) throw Invalid();
		int rate = setup.Get( 24 );
		return (Enumerable.Range( 0, known.Length ).MinBy( i => Math.Abs( known[i] - rate ) ), rate);
	}

	private protected override void Decode( RadioBits bits )
	{
		int used = 0;
		Array.Clear( mix );
		for ( var element = (RadioElement)bits.Get( 3 ); element != RadioElement.End; element = (RadioElement)bits.Get( 3 ) )
		{
			switch ( element )
			{
				case RadioElement.Single or RadioElement.LowEffects:
					bits.Skip( 4 );
					ReadSingle( bits, Channel( used++ ) );
					break;
				case RadioElement.Pair:
					bits.Skip( 4 );
					ReadPair( bits, Channel( used++ ), Channel( used++ ) );
					break;
				case RadioElement.Data: bits.SkipData(); break;
				case RadioElement.Program: SkipProgram( bits ); break;
				case RadioElement.Fill: bits.SkipFill(); break;
				default: throw Invalid();
			}
		}
		for ( int i = 0; i < mono.Length; i++ ) mono[i] = (short)Math.Clamp( MathF.Round( mix[i] / Math.Max( used, 1 ) ), short.MinValue, short.MaxValue );
		Write( mono );
	}

	RadioAacChannel Channel( int index )
	{
		const int MaxChannels = 16;
		if ( index >= MaxChannels ) throw Invalid();
		while ( channels.Count <= index ) channels.Add( new( rateIndex ) );
		return channels[index];
	}

	void ReadSingle( RadioBits bits, RadioAacChannel channel )
	{
		channel.Read( bits, sharedWindow: false );
		channel.Scale( ref noise );
		Finish( channel );
	}

	void ReadPair( RadioBits bits, RadioAacChannel left, RadioAacChannel right )
	{
		bool shared = bits.Flag();
		var masking = Masking.None;
		if ( shared )
		{
			left.ReadWindow( bits );
			right.ShareWindow( left );
			masking = ReadMask( bits, left.GroupedBands );
		}
		left.Read( bits, shared );
		right.Read( bits, shared );
		left.Scale( ref noise );
		right.Scale( ref noise );
		if ( shared ) RadioAacStereo.Join( left, right, mask, flipsIntensity: masking == Masking.PerBand );
		Finish( left );
		Finish( right );
	}

	Masking ReadMask( RadioBits bits, int bands )
	{
		var masking = (Masking)bits.Get( 2 );
		if ( masking == Masking.Reserved ) throw Invalid();
		for ( int i = 0; i < bands; i++ ) mask[i] = masking == Masking.PerBand ? bits.Flag() : masking == Masking.All;
		return masking;
	}

	void Finish( RadioAacChannel channel )
	{
		channel.ShapeNoise();
		synthesis.Add( channel, mix );
	}

	/// <summary>A program element describes speaker positions, which a mono mix has no use for.</summary>
	static void SkipProgram( RadioBits bits )
	{
		bits.Skip( 10 );
		int front = bits.Get( 4 ), side = bits.Get( 4 ), back = bits.Get( 4 ), low = bits.Get( 2 ), data = bits.Get( 3 ), coupling = bits.Get( 4 );
		if ( bits.Flag() ) bits.Skip( 4 );
		if ( bits.Flag() ) bits.Skip( 4 );
		if ( bits.Flag() ) bits.Skip( 3 );
		bits.Skip( (front + side + back + coupling) * 5 + (low + data) * 4 );
		bits.Align();
		bits.Skip( bits.Get( 8 ) * 8 );
	}
}
