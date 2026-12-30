namespace Overshoot;

/// <summary>
/// Native FLAC, RFC 9639 sections 8 and 9. Decode one local selection to mono
/// on a worker. No tag contents, file names or decoder state leave this call.
/// </summary>
internal static class RadioFlac
{
	const int Limit = 24 * 1024 * 1024;
	static readonly int[] Rates = { 0, 88200, 176400, 192000, 8000, 16000, 22050, 24000, 32000, 44100, 48000, 96000 };
	static readonly int[] Depths = { 0, 8, 12, 0, 16, 20, 24, 32 };
	static readonly int[][] Fixed =
	{
		Array.Empty<int>(), new[] { 1 }, new[] { 2, -1 }, new[] { 3, -3, 1 }, new[] { 4, -6, 4, -1 }
	};
	static readonly int[] HeaderCrc = CrcTable( 8, 0x07 );
	static readonly int[] FrameCrc = CrcTable( 16, 0x8005 );
	static readonly int[] LeadingZeros = CountZeros();

	internal static short[] Decode( byte[] data, out int rate )
	{
		rate = 0;
		var reader = new Reader( data );
		short[] result;
		do result = reader.ReadChunk(); while ( result == null );
		rate = reader.Rate;
		return result;
	}

	static InvalidOperationException Invalid() => new( "Invalid or unsupported FLAC stream." );

	static int[] CrcTable( int width, int polynomial )
	{
		var table = new int[256];
		int top = 1 << (width - 1);
		for ( int i = 0; i < table.Length; ++i )
		{
			int crc = i << (width - 8);
			for ( int b = 0; b < 8; ++b ) crc = (crc << 1) ^ ((crc & top) != 0 ? polynomial : 0);
			table[i] = crc & ((1 << width) - 1);
		}
		return table;
	}

	static int[] CountZeros()
	{
		var table = new int[256];
		table[0] = 8;
		for ( int i = 1; i < table.Length; ++i ) table[i] = table[i >> 1] - 1;
		return table;
	}

	internal sealed class Reader
	{
		const int Batch = 384 * 1024;
		readonly byte[] data;
		readonly int[] lpc = new int[32];
		int cursor, left;
		long bits;
		readonly int depth, channels, minBlock, maxBlock, minSize, maxSize, cap;
		readonly long total;
		bool lastMetadata;
		int mode = -1, fixedBlock, frames, written;
		int start, block, layout, channel;
		readonly long[] samples, sum;
		short[] output = Array.Empty<short>();
		internal int Rate { get; }

		// Big-endian bit reader. The low 'left' bits hold the remainder of the
		// last byte. Reads are at most 36 bits and never prefetch the next byte.
		long Read( int count )
		{
			while ( left < count )
			{
				if ( cursor >= data.Length ) throw Invalid();
				bits = (bits << 8) | data[cursor++];
				left += 8;
			}
			left -= count;
			return (bits >> left) & ((1L << count) - 1);
		}

		int Get( int count ) => (int)Read( count );
		long Signed( int count )
		{
			long sign = 1L << (count - 1);
			return (Read( count ) ^ sign) - sign;
		}

		// Consume a unary code a byte at a time. Bound the quotient before
		// shifting it into a folded residual, even on a long run of zeros.
		long Unary( long limit )
		{
			long zeros = 0;
			int word = (int)(bits & ((1 << left) - 1));
			if ( word == 0 )
			{
				zeros = left;
				do
				{
					if ( zeros > limit || cursor >= data.Length ) throw Invalid();
					word = data[cursor++];
					if ( word == 0 ) zeros += 8;
				} while ( word == 0 );
				bits = word;
				left = 8;
			}
			int after = 7 - LeadingZeros[word];
			zeros += left - after - 1;
			left = after;
			return zeros <= limit ? zeros : throw Invalid();
		}

		void Skip( int bytes )
		{
			if ( bytes > data.Length - cursor ) throw Invalid();
			cursor += bytes;
		}

		void Verify( int start, int width, int[] table )
		{
			int crc = 0;
			int shift = width - 8, mask = (1 << width) - 1;
			for ( int i = start; i < cursor; i++ )
				crc = ((crc << 8) & mask) ^ table[(crc >> shift) ^ data[i]];
			if ( Get( width ) != crc ) throw Invalid();
		}

		internal Reader( byte[] data )
		{
			if ( data == null || data.Length < 42 ) throw Invalid();
			this.data = data;
			if ( Read( 32 ) != 0x664c6143 ) throw Invalid(); // fLaC
			lastMetadata = Get( 1 ) != 0;
			if ( Get( 7 ) != 0 || Get( 24 ) != 34 ) throw Invalid();
			minBlock = Get( 16 );
			maxBlock = Get( 16 );
			minSize = Get( 24 );
			maxSize = Get( 24 );
			Rate = Get( 20 );
			channels = Get( 3 ) + 1;
			depth = Get( 5 ) + 1;
			total = Read( 36 );
			if ( total > Limit || Rate is < 8000 or > 192000 || depth < 8 ||
				minBlock < 16 || maxBlock < minBlock || maxSize != 0 && minSize > maxSize ) throw Invalid();
			Skip( 16 ); // Optional stream digest. Verify each header and frame CRC instead.
			samples = new long[maxBlock];
			sum = new long[maxBlock];
			cap = total == 0 ? Limit : (int)total;
		}

		// Resume between subframes. A single eight-channel frame can exceed
		// the worker budget. Keep its partial sum and verify its CRC before
		// publishing any of its samples. Null asks the caller for another turn.
		internal short[] ReadChunk()
		{
			int headers = 0;
			while ( !lastMetadata )
			{
				if ( ++headers > 4096 ) return null;
				lastMetadata = Get( 1 ) != 0;
				int type = Get( 7 );
				if ( type is 0 or 127 ) throw Invalid();
				Skip( Get( 24 ) );
			}
			int remaining = Batch;
			while ( block != 0 || cursor < data.Length )
			{
				if ( block == 0 )
				{
					start = cursor;
					block = Header( out layout );
					if ( block > maxBlock || block > cap - written ) throw Invalid();
					if ( frames == 0 ) fixedBlock = block;
					channel = 0;
				}
				for ( ; channel < channels; channel++ )
				{
					if ( block > remaining ) return null;
					remaining -= block;
					bool side = layout == 9 ? channel == 0 : layout >= 8 && channel == 1;
					Subframe( block, side ? depth + 1 : depth );
					Mix( block, layout, channel );
				}
				if ( Get( left ) != 0 ) throw Invalid(); // zero padding to a byte boundary
				Verify( start, 16, FrameCrc );
				int size = cursor - start;
				if ( size < minSize || maxSize != 0 && size > maxSize ) throw Invalid();
				if ( cursor < data.Length && (block < minBlock || mode == 0 && block != fixedBlock) ||
					mode == 0 && block > fixedBlock ) throw Invalid();

				// Do not reserve the declared sample count on an unverified header.
				// A zero count denotes an unknown length and gets the same hard limit.
				if ( written + block > output.Length )
				{
					int needed = Math.Max( written + block, Math.Max( 4096, output.Length * 2 ) );
					Array.Resize( ref output, Math.Min( cap, needed ) );
				}
				int up = Math.Max( 0, 16 - depth ), down = Math.Max( 0, depth - 16 );
				for ( int i = 0; i < block; ++i )
					output[written++] = (short)(((sum[i] << up) / channels) >> down);
				frames++;
				block = 0;
			}
			if ( frames == 0 || total != 0 && written != total ) throw Invalid();
			if ( written != output.Length ) Array.Resize( ref output, written );
			return output;
		}

		int Header( out int layout )
		{
			int start = cursor;
			if ( Get( 15 ) != 0x7ffc ) throw Invalid();
			int strategy = Get( 1 );
			if ( mode != -1 && mode != strategy ) throw Invalid();
			mode = strategy;
			int sizeCode = Get( 4 ), rateCode = Get( 4 );
			layout = Get( 4 );
			int depthCode = Get( 3 );
			if ( Get( 1 ) != 0 || layout > 10 || (layout < 8 ? layout + 1 : 2) != channels ||
				depthCode != 0 && Depths[depthCode] != depth ) throw Invalid();
			CheckNumber( mode == 0 ? frames : written );
			int block = sizeCode switch
			{
				0 => throw Invalid(),
				1 => 192,
				<= 5 => 144 << sizeCode,
				6 => Get( 8 ) + 1,
				7 => Get( 16 ) + 1,
				_ => 1 << sizeCode
			};
			int rate = rateCode switch
			{
				0 => Rate,
				12 => Get( 8 ) * 1000,
				13 => Get( 16 ),
				14 => Get( 16 ) * 10,
				15 => throw Invalid(),
				_ => Rates[rateCode]
			};
			if ( rate != Rate ) throw Invalid();
			Verify( start, 8, HeaderCrc );
			return block;
		}

		// FLAC's extended UTF-8 integer is a consecutive frame number on
		// fixed-block streams and the first sample index on variable streams.
		void CheckNumber( int expected )
		{
			int first = Get( 8 );
			if ( first < 128 )
			{
				if ( first != expected ) throw Invalid();
				return;
			}
			int length = LeadingZeros[255 ^ first];
			if ( length is < 2 or > 7 || mode == 0 && length > 6 ) throw Invalid();
			long value = first & (127 >> length);
			for ( int i = 1; i < length; i++ )
			{
				int tail = Get( 8 );
				if ( (tail & 192) != 128 ) throw Invalid();
				value = (value << 6) | (uint)(tail & 63);
			}
			long minimum = 1L << (length == 2 ? 7 : length * 5 - 4);
			if ( value < minimum || value != expected ) throw Invalid();
		}

		void Subframe( int block, int width )
		{
			if ( Get( 1 ) != 0 ) throw Invalid();
			int type = Get( 6 );
			int wasted = Get( 1 ) == 0 ? 0 : (int)Unary( width - 2 ) + 1;
			width -= wasted;
			if ( type == 0 ) Array.Fill( samples, Signed( width ), 0, block );
			else if ( type == 1 )
			{
				for ( int i = 0; i < block; i++ ) samples[i] = Signed( width );
			}
			else
			{
				if ( type < 8 || type is > 12 and < 32 ) throw Invalid();
				int order = type < 32 ? type - 8 : type - 31;
				if ( order >= block ) throw Invalid();
				for ( int i = 0; i < order; ++i ) samples[i] = Signed( width );
				int shift = 0;
				var coefficients = lpc;
				if ( type < 32 ) coefficients = Fixed[order];
				else
				{
					int precision = Get( 4 ) + 1;
					shift = (int)Signed( 5 );
					if ( precision == 16 || shift < 0 ) throw Invalid();
					for ( int i = 0; i < order; ++i ) lpc[i] = (int)Signed( precision );
				}
				Residual( block, order );
				// A side sample can use 33 signed bits. Range-check each restored
				// value before it participates in another 32-tap prediction.
				long bound = 1L << (width - 1);
				for ( int i = order; i < block; ++i )
				{
					long prediction = 0;
					for ( int j = 0; j < order; j++ )
						prediction += samples[i - 1 - j] * coefficients[j];
					long value = samples[i] + (prediction >> shift);
					if ( value < -bound || value >= bound ) throw Invalid();
					samples[i] = value;
				}
			}
			if ( wasted != 0 )
				for ( int i = 0; i < block; ++i ) samples[i] <<= wasted;
		}

		void Residual( int block, int order )
		{
			int method = Get( 2 ), parts = 1 << Get( 4 );
			int span = block / parts;
			if ( method > 1 || span <= order || span * parts != block ) throw Invalid();
			int width = 4 + method;
			int i = order;
			for ( int end = span; end <= block; end += span )
			{
				int k = Get( width );
				if ( k == (1 << width) - 1 )
				{
					int raw = Get( 5 );
					for ( ; i < end; i++ ) samples[i] = raw == 0 ? 0 : Signed( raw );
					continue;
				}
				const long max = 0xfffffffeL;
				for ( ; i < end; i++ )
				{
					long folded = (Unary( max >> k ) << k) | Read( k );
					if ( folded > max ) throw Invalid();
					samples[i] = (folded >> 1) ^ -(folded & 1);
				}
			}
		}

		void Mix( int block, int layout, int channel )
		{
			if ( channel == 0 ) { Array.Copy( samples, sum, block ); return; }
			if ( layout < 8 )
			{
				for ( int i = 0; i < block; ++i ) sum[i] += samples[i];
				return;
			}
			long bound = 1L << (depth - 1);
			for ( int i = 0; i < block; ++i )
			{
				long a = sum[i], b = samples[i];
				long l, r;
				if ( layout == 8 ) { l = a; r = a - b; }
				else if ( layout == 9 ) { l = a + b; r = b; }
				else { r = a - (b >> 1); l = r + b; }
				if ( l < -bound || l >= bound || r < -bound || r >= bound ) throw Invalid();
				sum[i] = l + r;
			}
		}
	}
}
