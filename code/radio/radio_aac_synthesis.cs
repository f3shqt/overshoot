namespace Overshoot;

using static RadioAacChannel;

/// <summary>Turns each channel's spectrum into sound and overlaps it with the packet before.</summary>
internal sealed class RadioAacSynthesis
{
	/// <summary>A long window that hands over to short blocks is flat on both sides of the short slope.</summary>
	const int Flat = (Frame - Block) / 2;

	static readonly float[] LongSine = Sine( Frame ), ShortSine = Sine( Block ), LongKaiser = Kaiser( Frame, 4 ), ShortKaiser = Kaiser( Block, 6 );
	readonly RadioTransform longTransform = new( Frame ), shortTransform = new( Block );
	readonly float[] samples = new float[Frame * 2], block = new float[Block * 2];

	static float[] Sine( int length ) => Enumerable.Range( 0, length ).Select( i => (float)Math.Sin( Math.PI / 2 * (i + .5) / length ) ).ToArray();

	static float[] Kaiser( int length, double alpha )
	{
		var kernel = Enumerable.Range( 0, length + 1 ).Select( i =>
		{
			double offset = 2.0 * i / length - 1;
			return Bessel( Math.PI * alpha * Math.Sqrt( 1 - offset * offset ) );
		} ).ToArray();
		double total = kernel.Sum(), sum = 0;
		return kernel.Take( length ).Select( k => (float)Math.Sqrt( (sum += k) / total ) ).ToArray();
	}

	static double Bessel( double x )
	{
		double sum = 1, term = 1;
		for ( int i = 1; term > sum * 1e-12; i++ )
		{
			term *= x * x / (4.0 * i * i);
			sum += term;
		}
		return sum;
	}

	static float[] LongSlope( bool kaiser ) => kaiser ? LongKaiser : LongSine;
	static float[] ShortSlope( bool kaiser ) => kaiser ? ShortKaiser : ShortSine;

	internal void Add( RadioAacChannel channel, float[] mix )
	{
		if ( channel.Window == WindowShape.Short ) RunShort( channel );
		else RunLong( channel );
		for ( int i = 0; i < Frame; i++ )
		{
			mix[i] += channel.Overlap[i] + samples[i];
			channel.Overlap[i] = samples[Frame + i];
		}
		channel.KaiserBefore = channel.Kaiser;
	}

	void RunLong( RadioAacChannel channel )
	{
		longTransform.Run( channel.Spectrum, samples );
		var rise = samples.AsSpan( 0, Frame );
		if ( channel.Window == WindowShape.Stop )
		{
			rise[..Flat].Clear();
			Rise( rise.Slice( Flat, Block ), ShortSlope( channel.KaiserBefore ) );
		}
		else Rise( rise, LongSlope( channel.KaiserBefore ) );

		var fall = samples.AsSpan( Frame, Frame );
		if ( channel.Window == WindowShape.Start )
		{
			Fall( fall.Slice( Flat, Block ), ShortSlope( channel.Kaiser ) );
			fall[(Flat + Block)..].Clear();
		}
		else Fall( fall, LongSlope( channel.Kaiser ) );
	}

	void RunShort( RadioAacChannel channel )
	{
		Array.Clear( samples );
		for ( int i = 0; i < Blocks; i++ )
		{
			shortTransform.Run( channel.Spectrum.AsSpan( i * Block, Block ), block );
			Rise( block.AsSpan( 0, Block ), ShortSlope( i == 0 ? channel.KaiserBefore : channel.Kaiser ) );
			Fall( block.AsSpan( Block, Block ), ShortSlope( channel.Kaiser ) );
			for ( int k = 0; k < block.Length; k++ ) samples[Flat + i * Block + k] += block[k];
		}
	}

	static void Rise( Span<float> part, float[] slope )
	{
		for ( int i = 0; i < part.Length; i++ ) part[i] *= slope[i];
	}

	static void Fall( Span<float> part, float[] slope )
	{
		for ( int i = 0; i < part.Length; i++ ) part[i] *= slope[part.Length - 1 - i];
	}
}
