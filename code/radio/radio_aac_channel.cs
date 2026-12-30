namespace Overshoot;

/// <summary>One AAC channel of one packet: reads its spectrum and undoes everything but the transform.</summary>
internal sealed class RadioAacChannel( int rateIndex )
{
	internal const int Frame = 1024, Blocks = 8, Block = Frame / Blocks, MaxGroupedBands = Blocks * 64;
	internal const int Noise = 13, OppositeIntensity = 14, Intensity = 15;
	const int EscapeBook = 11, ReservedBook = 12, ScaleCentre = 60, UnitScale = 100, NoiseOffset = 90, MaxScale = 255;
	internal enum WindowShape { Long, Start, Short, Stop }

	/// <summary>One scale band of one block. Index counts bands across groups of blocks, Start counts samples.</summary>
	internal readonly record struct Band( int Index, int Start, int Width );

	/// <summary>One noise shaping filter. Up means it runs towards higher frequencies.</summary>
	readonly record struct Filter( int Block, int FirstBand, int EndBand, bool Up, float[] Reflections );

	static readonly float[] Powers = Enumerable.Range( 0, 8192 ).Select( i => (float)Math.Pow( i, 4 / 3.0 ) ).ToArray();
	static readonly int[] MostShapedLongBands = { 31, 31, 34, 40, 42, 51, 46, 46, 42, 42, 42, 39 };
	static readonly int[] MostShapedShortBands = { 9, 9, 10, 14, 14, 14, 14, 14, 14, 14, 14, 14 };

	readonly int[] longBands = RadioAacTables.LongBands( rateIndex ), shortBands = RadioAacTables.ShortBands( rateIndex );
	readonly int[] quantized = new int[Frame];
	readonly int[] groupLengths = new int[Blocks];
	readonly List<Filter> filters = new();
	int groups, bandsPerGroup;

	internal readonly float[] Spectrum = new float[Frame], Overlap = new float[Frame];
	internal readonly int[] Books = new int[MaxGroupedBands], Scales = new int[MaxGroupedBands];
	internal WindowShape Window { get; private set; }
	/// <summary>A Kaiser window instead of a sine.</summary>
	internal bool Kaiser { get; private set; }
	internal bool KaiserBefore { get; set; }
	internal int GroupedBands => groups * bandsPerGroup;

	int[] Edges => Window == WindowShape.Short ? shortBands : longBands;
	internal static bool IsIntensity( int book ) => book is Intensity or OppositeIntensity;

	internal IEnumerable<Band> Bands()
	{
		var edges = Edges;
		for ( int group = 0, block = 0; group < groups; block += groupLengths[group++] )
			for ( int band = 0; band < bandsPerGroup; band++ )
				for ( int i = 0; i < groupLengths[group]; i++ )
					yield return new( group * bandsPerGroup + band, (block + i) * Block + edges[band], edges[band + 1] - edges[band] );
	}

	// ---- Reading ----

	internal void ReadWindow( RadioBits bits )
	{
		bits.Skip( 1 );
		Window = (WindowShape)bits.Get( 2 );
		Kaiser = bits.Flag();
		groups = 1;
		groupLengths[0] = 1;
		if ( Window == WindowShape.Short )
		{
			bandsPerGroup = bits.Get( 4 );
			for ( int block = 1; block < Blocks; block++ )
			{
				bool joinsGroup = bits.Flag();
				if ( joinsGroup ) groupLengths[groups - 1]++;
				else groupLengths[groups++] = 1;
			}
		}
		else
		{
			bandsPerGroup = bits.Get( 6 );
			bool predicted = bits.Flag();
			if ( predicted ) throw RadioReader.Invalid();
		}
		if ( bandsPerGroup >= Edges.Length ) throw RadioReader.Invalid();
	}

	internal void ShareWindow( RadioAacChannel other )
	{
		Window = other.Window;
		Kaiser = other.Kaiser;
		groups = other.groups;
		bandsPerGroup = other.bandsPerGroup;
		other.groupLengths.CopyTo( groupLengths, 0 );
	}

	internal void Read( RadioBits bits, bool sharedWindow )
	{
		int gain = bits.Get( 8 );
		if ( !sharedWindow ) ReadWindow( bits );
		ReadBooks( bits );
		ReadScales( bits, gain );
		var pulses = bits.Flag() ? ReadPulses( bits ) : Array.Empty<(int, int)>();
		filters.Clear();
		if ( bits.Flag() ) ReadFilters( bits );
		bool gainControlled = bits.Flag();
		if ( gainControlled ) throw RadioReader.Invalid();
		ReadSpectrum( bits );
		foreach ( var (at, amount) in pulses ) quantized[at] += quantized[at] > 0 ? amount : -amount;
	}

	void ReadBooks( RadioBits bits )
	{
		int width = Window == WindowShape.Short ? 3 : 5, more = (1 << width) - 1;
		for ( int group = 0; group < groups; group++ )
			for ( int band = 0; band < bandsPerGroup; )
			{
				int book = bits.Get( 4 ), length = 0, part;
				do length += part = bits.Get( width ); while ( part == more );
				if ( book == ReservedBook || length == 0 || length > bandsPerGroup - band ) throw RadioReader.Invalid();
				Array.Fill( Books, book, group * bandsPerGroup + band, length );
				band += length;
			}
	}

	void ReadScales( RadioBits bits, int gain )
	{
		int scale = gain, position = 0, noise = gain - NoiseOffset;
		bool firstNoise = true;
		int Step() => RadioAacTables.Scales.Read( bits ) - ScaleCentre;
		for ( int i = 0; i < GroupedBands; i++ )
		{
			if ( Books[i] == 0 ) Scales[i] = 0;
			else if ( IsIntensity( Books[i] ) ) Scales[i] = position += Step();
			else if ( Books[i] == Noise )
			{
				noise += firstNoise ? bits.Get( 9 ) - 256 : Step();
				firstNoise = false;
				Scales[i] = noise;
			}
			else
			{
				Scales[i] = scale += Step();
				if ( scale is < 0 or > MaxScale ) throw RadioReader.Invalid();
			}
		}
	}

	(int At, int Amount)[] ReadPulses( RadioBits bits )
	{
		if ( Window == WindowShape.Short ) throw RadioReader.Invalid();
		var pulses = new (int, int)[bits.Get( 2 ) + 1];
		int band = bits.Get( 6 );
		if ( band >= longBands.Length ) throw RadioReader.Invalid();
		int at = longBands[band];
		for ( int i = 0; i < pulses.Length; i++ )
		{
			at += bits.Get( 5 );
			if ( at >= Frame ) throw RadioReader.Invalid();
			pulses[i] = (at, bits.Get( 4 ));
		}
		return pulses;
	}

	void ReadFilters( RadioBits bits )
	{
		bool brief = Window == WindowShape.Short;
		int most = brief ? 7 : 12;
		for ( int block = 0; block < (brief ? Blocks : 1); block++ )
		{
			int count = bits.Get( brief ? 1 : 2 ), top = Edges.Length - 1;
			int resolution = count > 0 ? 3 + bits.Get( 1 ) : 0;
			for ( int i = 0; i < count; i++ )
			{
				int bottom = Math.Max( 0, top - bits.Get( brief ? 4 : 6 ) ), order = bits.Get( brief ? 3 : 5 );
				if ( order > most ) throw RadioReader.Invalid();
				if ( order > 0 )
				{
					bool down = bits.Flag();
					int width = resolution - bits.Get( 1 );
					var reflections = new float[order];
					for ( int k = 0; k < order; k++ ) reflections[k] = Reflection( bits.Signed( width ), resolution );
					filters.Add( new( block, bottom, top, !down, reflections ) );
				}
				top = bottom;
			}
		}
	}

	static float Reflection( int value, int resolution )
	{
		float steps = (1 << (resolution - 1)) + (value >= 0 ? -.5f : .5f);
		return MathF.Sin( value * MathF.PI / 2 / steps );
	}

	void ReadSpectrum( RadioBits bits )
	{
		Array.Clear( quantized );
		foreach ( var band in Bands() )
		{
			int book = Books[band.Index];
			if ( book is 0 or >= Noise ) continue;
			int end = band.Start + band.Width;
			if ( book <= 4 ) for ( int at = band.Start; at < end; at += 4 ) ReadFour( bits, book, at );
			else for ( int at = band.Start; at < end; at += 2 ) ReadTwo( bits, book, at );
		}
	}

	void ReadFour( RadioBits bits, int book, int at )
	{
		bool signed = book <= 2;
		int code = RadioAacTables.Spectra[book - 1].Read( bits );
		for ( int i = 3; i >= 0; i--, code /= 3 ) quantized[at + i] = code % 3 - (signed ? 1 : 0);
		if ( signed ) return;
		for ( int i = 0; i < 4; i++ ) ReadSign( bits, at + i );
	}

	void ReadTwo( RadioBits bits, int book, int at )
	{
		bool signed = book <= 6;
		int values = book switch { <= 6 => 9, <= 8 => 8, <= 10 => 13, _ => 17 };
		int code = RadioAacTables.Spectra[book - 1].Read( bits ), centre = signed ? 4 : 0;
		quantized[at] = code / values - centre;
		quantized[at + 1] = code % values - centre;
		if ( signed ) return;
		ReadSign( bits, at );
		ReadSign( bits, at + 1 );
		if ( book != EscapeBook ) return;
		ReadEscape( bits, at );
		ReadEscape( bits, at + 1 );
	}

	void ReadSign( RadioBits bits, int at )
	{
		if ( quantized[at] != 0 && bits.Flag() ) quantized[at] = -quantized[at];
	}

	void ReadEscape( RadioBits bits, int at )
	{
		const int Escape = 16, MostBits = 12;
		if ( Math.Abs( quantized[at] ) != Escape ) return;
		int width = 4;
		while ( bits.Flag() )
			if ( ++width > MostBits ) throw RadioReader.Invalid();
		int size = (1 << width) + bits.Get( width );
		quantized[at] = quantized[at] < 0 ? -size : size;
	}

	// ---- Rebuilding the spectrum ----

	internal void Scale( ref uint noise )
	{
		Array.Clear( Spectrum );
		foreach ( var band in Bands() )
		{
			int book = Books[band.Index];
			if ( book == 0 || IsIntensity( book ) ) continue;
			if ( book == Noise ) FillNoise( band, ref noise );
			else
			{
				float gain = MathF.Pow( 2, (Scales[band.Index] - UnitScale) / 4f );
				for ( int i = band.Start; i < band.Start + band.Width; i++ )
				{
					int size = Math.Abs( quantized[i] );
					if ( size >= Powers.Length ) throw RadioReader.Invalid();
					Spectrum[i] = MathF.Sign( quantized[i] ) * Powers[size] * gain;
				}
			}
		}
	}

	/// <summary>The encoder only sent how loud this band's hiss was, so make some of the same loudness.</summary>
	void FillNoise( Band band, ref uint noise )
	{
		var values = Spectrum.AsSpan( band.Start, band.Width );
		float energy = 0;
		for ( int i = 0; i < values.Length; i++ )
		{
			noise = unchecked( noise * 1664525 + 1013904223 );
			values[i] = unchecked( (int)noise ) / (float)int.MaxValue;
			energy += values[i] * values[i];
		}
		float gain = MathF.Pow( 2, Scales[band.Index] / 4f ) / MathF.Sqrt( Math.Max( energy, 1e-9f ) );
		for ( int i = 0; i < values.Length; i++ ) values[i] *= gain;
	}

	/// <summary>Temporal noise shaping: filters across frequency to put quantisation noise under the loud moments.</summary>
	internal void ShapeNoise()
	{
		int most = Math.Min( bandsPerGroup, (Window == WindowShape.Short ? MostShapedShortBands : MostShapedLongBands)[rateIndex] );
		foreach ( var filter in filters )
		{
			int start = Edges[Math.Min( filter.FirstBand, most )], count = Edges[Math.Min( filter.EndBand, most )] - start;
			var part = Spectrum.AsSpan( filter.Block * Block + start, count );
			var taps = Taps( filter.Reflections );
			if ( !filter.Up ) part.Reverse();
			for ( int i = 0; i < part.Length; i++ )
				for ( int k = 1; k <= Math.Min( i, taps.Length ); k++ ) part[i] -= part[i - k] * taps[k - 1];
			if ( !filter.Up ) part.Reverse();
		}
	}

	static float[] Taps( float[] reflections )
	{
		var taps = new float[reflections.Length];
		for ( int order = 0; order < taps.Length; order++ )
		{
			float reflection = reflections[order];
			var before = taps[..order];
			for ( int i = 0; i < order; i++ ) taps[i] = before[i] + reflection * before[order - 1 - i];
			taps[order] = reflection;
		}
		return taps;
	}
}
