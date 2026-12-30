using System.Buffers.Binary;
using System.IO;
using System.Text;
using Overshoot;

/// <summary>Boombox checks. Every sound in here is calculated, no music folder is ever opened.</summary>
public static class RadioChecks
{
	const int Hz = 32000;

	static short[] Sine( int rate, float seconds, float hz = 440, float level = 9000 )
	{
		var data = new short[(int)(rate * seconds)];
		for ( int i = 0; i < data.Length; i++ ) data[i] = (short)(MathF.Sin( i * hz * MathF.Tau / rate ) * level);
		return data;
	}

	static bool Throws( Action work )
	{
		try { work(); return false; }
		catch ( IndexOutOfRangeException ) { return false; }
		catch ( Exception ) { return true; }
	}

	/// <summary>Damaged input may decode or be refused. It may not hang, run out of memory or read past the end.</summary>
	static void Hostile( Check c, string name, byte[] good, Action<byte[]> decode, int rounds = 500 )
	{
		var random = new Random( 5 );
		int accepted = 0, stray = 0;
		void Try( byte[] bytes )
		{
			try { decode( bytes ); accepted++; }
			catch ( Exception e ) when ( e is InvalidOperationException or FormatException or NotSupportedException ) { }
			catch ( Exception ) { stray++; }
		}
		for ( int i = 0; i < rounds; i++ )
		{
			var bytes = (byte[])good.Clone();
			for ( int j = 0; j < 3; j++ ) bytes[random.Next( Math.Min( bytes.Length, j == 0 ? 64 : bytes.Length ) )] = (byte)random.Next( 256 );
			Try( bytes );
			var noise = new byte[random.Next( 200 )];
			random.NextBytes( noise );
			Try( noise );
		}
		// The game turns any exception into "Couldn’t decode this file."
		c.Note( $"{name}: {accepted} damaged files still decoded, {stray} ended in another exception" );
		int cut = 0;
		for ( int i = 0; i < 60; i++ )
			if ( !Throws( () => decode( good.AsSpan( 0, good.Length * i / 60 ).ToArray() ) ) ) cut++;
		c.That( cut == 0, $"{name} refuses truncated files ({cut} got through)" );
	}

	static byte[] Join( params byte[][] parts ) => parts.SelectMany( p => p ).ToArray();
	static byte[] Tag( string text ) => Encoding.ASCII.GetBytes( text );
	static byte[] L16( int v ) => new[] { (byte)v, (byte)(v >> 8) };
	static byte[] L32( int v ) => new[] { (byte)v, (byte)(v >> 8), (byte)(v >> 16), (byte)(v >> 24) };
	static byte[] B16( int v ) => new[] { (byte)(v >> 8), (byte)v };
	static byte[] B32( int v ) => new[] { (byte)(v >> 24), (byte)(v >> 16), (byte)(v >> 8), (byte)v };

	static byte[] Wave( short[] mono, int rate, int bits, bool real = false, int channels = 1 )
	{
		var body = new List<byte>();
		foreach ( short s in mono )
			for ( int ch = 0; ch < channels; ch++ )
				body.AddRange( real ? BitConverter.GetBytes( s / 32768f ) : bits switch
				{
					8 => new[] { (byte)((s >> 8) + 128) },
					16 => L16( s ),
					24 => new byte[] { 0, (byte)s, (byte)(s >> 8) },
					_ => L32( s << 16 )
				} );
		int stride = channels * bits / 8;
		var fmt = Join( L16( real ? 3 : 1 ), L16( channels ), L32( rate ), L32( rate * stride ), L16( stride ), L16( bits ) );
		var rest = Join( Tag( "WAVEfmt " ), L32( fmt.Length ), fmt, Tag( "data" ), L32( body.Count ), body.ToArray() );
		return Join( Tag( "RIFF" ), L32( rest.Length ), rest );
	}

	static byte[] Aiff( short[] mono, bool little )
	{
		var rate = new byte[] { 0x40, 0x0d, 0xfa, 0, 0, 0, 0, 0, 0, 0 }; // 32000 as an 80 bit number
		var comm = Join( B16( 1 ), B32( mono.Length ), B16( 16 ), rate, little ? Join( Tag( "sowt" ), new byte[] { 0, 0 } ) : Array.Empty<byte>() );
		var ssnd = Join( new byte[8], mono.SelectMany( s => little ? L16( s ) : B16( s ) ).ToArray() );
		var body = Join( Tag( little ? "AIFC" : "AIFF" ), little ? Join( Tag( "FVER" ), B32( 4 ), B32( unchecked( (int)0xa2805140 ) ) ) : Array.Empty<byte>(),
			Tag( "COMM" ), B32( comm.Length ), comm, Tag( "SSND" ), B32( ssnd.Length ), ssnd );
		return Join( Tag( "FORM" ), B32( body.Length ), body );
	}

	sealed class Bits
	{
		public readonly List<byte> Bytes = new();
		int free;
		public void Put( long value, int count )
		{
			for ( int i = count - 1; i >= 0; i-- )
			{
				if ( free == 0 ) { Bytes.Add( 0 ); free = 8; }
				free--;
				Bytes[^1] |= (byte)(((value >> i) & 1) << free);
			}
		}
		public void Pad() => free = 0;
		public int Crc( int from, int width, int polynomial )
		{
			int crc = 0, top = 1 << (width - 1);
			for ( int i = from; i < Bytes.Count; i++ )
			{
				crc ^= Bytes[i] << (width - 8);
				for ( int b = 0; b < 8; b++ ) crc = ((crc & top) != 0 ? (crc << 1) ^ polynomial : crc << 1) & ((1 << width) - 1);
			}
			return crc;
		}
	}

	/// <summary>Left and side channels, the first as plain samples and the second predicted with Rice codes.</summary>
	static byte[] Flac( short[] left, short[] right )
	{
		const int Block = 4096;
		var w = new Bits();
		w.Put( 0x664c6143, 32 );
		w.Put( 1, 1 ); w.Put( 0, 7 ); w.Put( 34, 24 );
		w.Put( Block, 16 ); w.Put( Block, 16 ); w.Put( 0, 24 ); w.Put( 0, 24 );
		w.Put( Hz, 20 ); w.Put( 1, 3 ); w.Put( 15, 5 ); w.Put( left.Length, 36 );
		for ( int i = 0; i < 16; i++ ) w.Put( 0, 8 );
		for ( int start = 0, frame = 0; start < left.Length; start += Block, frame++ )
		{
			int n = Math.Min( Block, left.Length - start ), at = w.Bytes.Count;
			w.Put( 0x7ffc, 15 ); w.Put( 0, 1 ); w.Put( 7, 4 ); w.Put( 0, 4 ); w.Put( 8, 4 ); w.Put( 0, 3 ); w.Put( 0, 1 );
			w.Put( frame, 8 );
			w.Put( n - 1, 16 );
			w.Put( w.Crc( at, 8, 0x07 ), 8 );
			w.Put( 0, 1 ); w.Put( 1, 6 ); w.Put( 0, 1 );
			for ( int i = 0; i < n; i++ ) w.Put( left[start + i], 16 );
			int Side( int i ) => left[start + i] - right[start + i];
			w.Put( 0, 1 ); w.Put( 9, 6 ); w.Put( 0, 1 );
			w.Put( Side( 0 ), 17 );
			w.Put( 0, 2 ); w.Put( 0, 4 ); w.Put( 8, 4 );
			for ( int i = 1; i < n; i++ )
			{
				int delta = Side( i ) - Side( i - 1 ), folded = delta < 0 ? -delta * 2 - 1 : delta * 2;
				for ( int q = folded >> 8; q > 0; q-- ) w.Put( 0, 1 );
				w.Put( 1, 1 ); w.Put( folded & 255, 8 );
			}
			w.Pad();
			w.Put( w.Crc( at, 16, 0x8005 ), 16 );
		}
		return w.Bytes.ToArray();
	}

	static byte[] Page( int flags, long granule, int sequence, params byte[][] packets )
	{
		var lacing = new List<byte>();
		foreach ( var p in packets )
		{
			for ( int left = p.Length; ; left -= 255 )
			{
				lacing.Add( (byte)Math.Min( left, 255 ) );
				if ( left < 255 ) break;
			}
		}
		var page = Join( Tag( "OggS" ), new byte[] { 0, (byte)flags }, BitConverter.GetBytes( granule ), L32( 77 ), L32( sequence ), new byte[4],
			new[] { (byte)lacing.Count }, lacing.ToArray(), Join( packets ) );
		uint crc = 0;
		foreach ( byte b in page )
		{
			crc ^= (uint)b << 24;
			for ( int i = 0; i < 8; i++ ) crc = (crc & 0x80000000) != 0 ? (crc << 1) ^ 0x04c11db7 : crc << 1;
		}
		BinaryPrimitives.WriteUInt32LittleEndian( page.AsSpan( 22 ), crc );
		return page;
	}

	static byte[] Opus()
	{
		var head = Join( Tag( "OpusHead" ), new byte[] { 1, 1 }, L16( 312 ), L32( 48000 ), L16( 0 ), new byte[] { 0 } );
		var tags = Join( Tag( "OpusTags" ), L32( 4 ), Tag( "test" ), L32( 0 ) );
		byte[] Packet( int size ) => Join( new byte[] { 0xf8 }, new byte[size] ); // one 20 ms frame
		return Join( Page( 2, 0, 0, head ), Page( 0, 0, 1, tags ), Page( 0, 1920, 2, Packet( 90 ), Packet( 300 ) ), Page( 4, 3800, 3, Packet( 60 ), Packet( 255 ) ) );
	}

	static void Decoders( Check c )
	{
		var tone = Sine( Hz, .5f );
		bool Same( short[] a, int allow ) => a.Length == tone.Length && a.Zip( tone ).All( p => Math.Abs( p.First - p.Second ) <= allow );
		foreach ( var (bits, real, channels, allow) in new[] { (8, false, 1, 256), (16, false, 1, 0), (16, false, 2, 0), (24, false, 2, 0), (32, false, 1, 0), (32, true, 2, 1) } )
			c.That( Same( RadioWave.Decode( Wave( tone, Hz, bits, real, channels ), out int rate ), allow ) && rate == Hz, $"WAV {bits} bit, float {real}, {channels} channels" );
		Hostile( c, "WAV", Wave( tone, Hz, 16 ), b => RadioWave.Decode( b, out _ ) );
		var loud = Wave( tone, Hz, 32, true );
		BitConverter.GetBytes( float.NaN ).CopyTo( loud, 60 );
		c.That( Throws( () => RadioWave.Decode( loud, out _ ) ), "WAV refuses samples that are not numbers" );

		foreach ( bool little in new[] { false, true } )
		{
			var file = Aiff( tone, little );
			c.That( Same( RadioAiff.Decode( file, out int rate ), 0 ) && rate == Hz, $"AIFF, little endian {little}" );
			Hostile( c, little ? "AIFC" : "AIFF", file, b => RadioAiff.Decode( b, out _ ) );
		}

		var right = Sine( Hz, .5f, 660, 5000 );
		var flac = Flac( tone, right );
		var mixed = RadioFlac.Decode( flac, out int flacRate );
		c.That( flacRate == Hz && mixed.Length == tone.Length && Enumerable.Range( 0, mixed.Length ).All( i => mixed[i] == (tone[i] + right[i]) / 2 ), "FLAC with a predicted side channel" );
		Hostile( c, "FLAC", flac, b => RadioFlac.Decode( b, out _ ) );
		var flipped = (byte[])flac.Clone();
		flipped[flac.Length / 2] ^= 4;
		c.That( Throws( () => RadioFlac.Decode( flipped, out _ ) ), "FLAC checks its checksums" );

		var ogg = Opus();
		var opus = RadioOpus.Parse( ogg );
		c.That( opus.Packets.Count == 4 && opus.EndFrame == 3800 && opus.PreSkip == 312 && opus.Samples.All( s => s == 960 ), "Ogg Opus packets" );
		Hostile( c, "Ogg Opus", ogg, b => RadioOpus.Parse( b ) );

		c.That( RadioLimits.Problem( "a.mp3", new byte[33 << 20] ) != null && RadioLimits.SizeProblem( "a.flac", 97L << 20 ) != null && RadioLimits.SizeProblem( "a.wav", 0 ) != null, "size limits" );
		var random = new Random( 9 );
		for ( int i = 0; i < 300; i++ )
		{
			var junk = new byte[random.Next( 1, 4000 )];
			random.NextBytes( junk );
			if ( i % 2 == 0 && junk.Length > 5 ) { Tag( "OggS" ).CopyTo( junk, 0 ); junk[4] = 0; }
			RadioLimits.Problem( i % 2 == 0 ? "a.ogg" : "a.mp3", junk );
		}
	}

	static void Levels( Check c )
	{
		var tone = RadioPcm.Check( Sine( Hz, 1 ), Hz );
		c.That( tone.Error == null && tone.Mono[0] == 0 && tone.Mono[^1] == 0, "a clean tone passes and gets soft edges" );
		c.That( RadioPcm.Check( Sine( Hz, 1, 440, 32767 ), Hz ).Mono.Max() <= 26000, "headroom" );
		var random = new Random( 3 );
		c.That( RadioPcm.Check( Enumerable.Range( 0, Hz ).Select( _ => (short)random.Next( -32768, 32768 ) ).ToArray(), Hz ).Error != null, "full scale static is refused" );
		c.That( RadioPcm.Check( null, Hz ).Error != null && RadioPcm.Check( new short[0], Hz ).Error != null && RadioPcm.Check( new short[99], 100 ).Error != null, "nothing to play" );

		var source = new RadioAudio( tone.Mono, Hz );
		var heard = new List<short>();
		var block = new short[RadioAudio.Samples];
		while ( !source.Ended )
		{
			var data = source.Next( false );
			c.That( RadioAudio.Valid( data ), "a sent block is valid" );
			RadioAudio.Decode( data, block );
			heard.AddRange( block );
		}
		double noise = 0, signal = 0;
		for ( int i = 0; i < tone.Mono.Length; i++ )
		{
			signal += (double)tone.Mono[i] * tone.Mono[i];
			noise += Math.Pow( tone.Mono[i] - heard[i], 2 );
		}
		c.That( signal > noise * 300, $"the lobby stream is clean, {10 * Math.Log10( signal / noise ):0} dB" );
		c.That( !RadioAudio.Valid( null ) && !RadioAudio.Valid( new byte[RadioAudio.Bytes - 1] ), "block size" );
		var wild = new byte[RadioAudio.Bytes];
		wild[2] = 89;
		c.That( !RadioAudio.Valid( wild ), "block step index" );
		for ( int i = 0; i < 100; i++ )
		{
			random.NextBytes( wild );
			wild[2] %= 89;
			RadioAudio.Decode( wild, block );
		}
	}

	static void Titles( Check c )
	{
		c.That( RadioManifest.Clean( "Warm evening.mp3" ) == "Warm evening" && RadioManifest.Clean( "v1.2 mix.flac" ) == "v1.2 mix", "extensions go" );
		c.That( RadioManifest.Clean( "a\u0007b\tc\u202egpj\n .wav" ) == "ab cgpj", $"controls go: {RadioManifest.Clean( "a\u0007b\tc\u202egpj\n .wav" )}" );
		c.That( RadioManifest.Clean( ".mp3" ) == "Untitled" && RadioManifest.Clean( "\u200b\ud800.mp3" ) == "Untitled" && RadioManifest.Clean( null ) == "Untitled", "never blank" );
		var edge = new string( 'x', 79 ) + "\U0001F600tail.ogg";
		c.That( RadioManifest.Clean( edge ) == new string( 'x', 79 ), "80 characters without half an emoji" );
		var twins = RadioManifest.Name( new[] { "Song.flac", "Song.mp3", "Song (2).wav", new string( 'y', 90 ) + ".mp3", new string( 'y', 95 ) + ".mp3" } );
		c.That( twins.Distinct().Count() == 5 && twins.All( t => t.Length <= 80 && RadioManifest.Clean( t + ".mp3" ) == t ), "every title is unique and still clean" );

		var list = new RadioManifest( 41, Enumerable.Range( 0, 500 ).Select( i => $"{i} {new string( '\u4e16', 70 )}" ) );
		var bytes = list.Encode();
		var back = RadioManifest.Decode( bytes );
		c.That( back?.Revision == 41 && back.Titles.SequenceEqual( list.Titles ), "a full library survives the trip" );
		c.That( RadioManifest.Decode( new RadioManifest( 1, Enumerable.Range( 0, 501 ).Select( i => $"{i}" ) ).Encode() ) == null, "501 tracks are refused" );
		c.That( RadioManifest.Decode( new RadioManifest( 1, new[] { new string( 'z', 81 ) } ).Encode() ) == null, "a long title is refused" );
		c.That( RadioManifest.Decode( new RadioManifest( 1, new[] { "a", "a" } ).Encode() ) == null && RadioManifest.Decode( new RadioManifest( 1, new[] { "a\nb" } ).Encode() ) == null &&
			RadioManifest.Decode( new RadioManifest( 1, new[] { "" } ).Encode() ) == null && RadioManifest.Decode( new RadioManifest( 0, new[] { "a" } ).Encode() ) == null, "double, dirty, blank or unnumbered lists are refused" );
		c.That( RadioManifest.Decode( bytes.Append( (byte)0 ).ToArray() ) == null && RadioManifest.Decode( null ) == null, "nothing may follow the list" );
		var small = new RadioManifest( 7, new[] { "One", "Two" } ).Encode();
		c.That( Enumerable.Range( 0, small.Length ).All( n => RadioManifest.Decode( small.AsSpan( 0, n ).ToArray() ) == null ), "truncated lists are refused" );
		var random = new Random( 1 );
		for ( int i = 0; i < 2000; i++ )
		{
			var junk = (byte[])small.Clone();
			junk[random.Next( junk.Length )] = (byte)random.Next( 256 );
			if ( RadioManifest.Decode( junk ) is { } read ) c.That( read.Titles.Length <= 500 && read.Titles.All( t => t.Length is > 0 and <= 80 && !t.Any( char.IsControl ) ), "whatever decodes is clean" );
		}
	}

	static RadioManifest List( int revision, params string[] titles ) => new( revision, titles );

	static void Order( Check c )
	{
		var all = RadioTrack.Combine( new Dictionary<int, RadioManifest> { [0] = List( 1, "Apple", "cherry", "Elder" ), [2] = List( 9, "Banana", "Cherry", "Date" ) } );
		c.That( string.Join( ",", all.Select( t => $"{t.Title}{t.Slot}" ) ) == "Apple0,Banana2,cherry0,Cherry2,Date2,Elder0", "one list, sorted by title" );
		foreach ( bool shuffle in new[] { false, true } )
			for ( int seed = 0; seed < 50; seed++ )
			{
				var queue = new RadioQueue( shuffle, new Random( seed ) );
				var bad = all[seed % 5].Key;
				var tried = new List<RadioTrack> { all[5] };
				queue.Start( all[5] );
				while ( tried.Count < all.Count * 5 )
				{
					var next = queue.Next( all, tried[^1] ).Value;
					if ( next.Key == bad ) queue.Reject( next );
					tried.Add( next );
				}
				c.That( Enumerable.Range( 0, 5 ).All( pass => tried.Skip( pass * all.Count ).Take( all.Count ).Distinct().Count() == all.Count ), $"every pass visits each track once, shuffle {shuffle}, seed {seed}" );
				c.That( tried.Zip( tried.Skip( 1 ) ).All( p => p.First != p.Second ), "never the same track twice in a row" );
				if ( !shuffle ) c.That( tried.Skip( 1 ).Take( 6 ).SequenceEqual( all ), "without shuffle the list plays in order" );
			}
		var none = new RadioQueue( true, new Random( 2 ) );
		RadioTrack? at = all[0];
		none.Start( all[0] );
		int tries = 0;
		while ( at != null && tries++ < 100 )
		{
			none.Reject( at.Value );
			at = none.Next( all, at.Value );
		}
		c.That( at == null && tries == all.Count, $"a list of bad tracks ends after one try each: {tries}" );
		var lone = new RadioQueue( false );
		var one = all.Take( 1 ).ToList();
		lone.Start( one[0] );
		c.That( lone.Next( one, one[0] )?.Key == one[0].Key && new RadioQueue( false ).Next( new List<RadioTrack>(), one[0] ) == null, "one track repeats, no tracks stop" );
	}

	static readonly byte[] Block = new RadioAudio( Sine( Hz, 1 ), Hz ).Next();

	static void Transport( Check c )
	{
		var boxes = new Dictionary<int, Vector3> { [10] = new( 0, 0, 0 ), [11] = new( 100, 0, 0 ), [12] = new( 5000, 0, 0 ), [13] = new( 5100, 0, 0 ) };
		RadioHost Fresh( bool local = false ) => new( id => boxes.TryGetValue( id, out var p ) ? p : null, local, new Random( 4 ) );
		var host = Fresh();
		double now = 100;
		string Do( RadioAction action, int box = 10, RadioTrack track = default ) => host.Control( action, box, track, false, now += 1 );
		RadioGroup Now( int box = 10 ) => host.At( box );
		bool Feed( int slot, int count = 12 )
		{
			var g = Now();
			bool all = true;
			for ( int i = 1; i <= count; i++ ) all &= host.Frame( slot, g.Id, g.Epoch, g.Epoch * 100 + i, Block, now += .05 );
			return all;
		}

		host.Publish( 0, List( 5, "Alpha", "Delta" ), now );
		host.Publish( 1, List( 8, "Bravo", "Echo" ), now );
		c.That( Do( RadioAction.Pick, 10, new( 1, 7, 0, null ) ) != null && Do( RadioAction.Pick, 10, new( 1, 8, 2, null ) ) != null && Do( RadioAction.Pick, 10, new( 1, 8, -1, null ) ) != null &&
			Do( RadioAction.Pick, 10, new( 3, 8, 0, null ) ) != null && Do( RadioAction.Pick, 99, new( 0, 5, 0, null ) ) != null && host.State.Groups.Length == 0, "only published tracks at real boomboxes" );
		c.That( Do( RadioAction.Pick, 10, new( 0, 5, 0, "C:/secret.mp3" ) ) == null && Now() is { Slot: 0, Title: "Alpha", Paused: false, Epoch: 1, Take: 1, Multiple: true }, "the title comes from the list, not the request" );

		var g = Now();
		c.That( !host.Frame( 1, g.Id, g.Epoch, 1, Block, now ) && !host.Frame( 0, g.Id, g.Epoch + 1, 1, Block, now ) && !host.Frame( 0, g.Id + 1, g.Epoch, 1, Block, now ), "wrong player, epoch or group" );
		c.That( host.Frame( 0, g.Id, g.Epoch, 1, Block, now ) && !host.Frame( 0, g.Id, g.Epoch, 1, Block, now ) && host.Frame( 0, g.Id, g.Epoch, 3, Block, now ) && host.Frame( 0, g.Id, g.Epoch, 2, Block, now ), "duplicates go, reordering is fine" );
		int through = 0;
		for ( int i = 10; i < 60; i++ ) if ( host.Frame( 0, g.Id, g.Epoch, i, Block, now ) ) through++;
		c.That( through <= 3, $"a burst is limited: {through}" );
		c.That( !host.Frame( 0, g.Id, g.Epoch, 61, new byte[5], now + 5 ), "broken frames" );

		host.Finished( 1, g.Id, g.Epoch, now );
		host.Finished( 0, g.Id, g.Epoch - 1, now );
		host.Failed( 1, g.Id, g.Epoch, now );
		c.That( Now().Take == 1, "only the right player can end a track" );
		c.That( Feed( 0 ), "steady frames pass" );
		host.Finished( 0, g.Id, g.Epoch, now );
		c.That( Now() is { Slot: 1, Title: "Bravo", Take: 2, Epoch: 2 }, "the next track moves to the other player" );
		c.That( !host.Frame( 0, g.Id, 2, 900, Block, now + 1 ) && Feed( 1 ), "and so does the right to send" );

		Do( RadioAction.Pause );
		c.That( Now() is { Paused: true, Epoch: 2 } && !host.Frame( 1, g.Id, 2, 500, Block, now + 1 ), "paused means silent" );
		Do( RadioAction.Play );
		c.That( Now() is { Paused: false, Epoch: 3, Take: 2 }, "resuming keeps the track and starts new frames" );
		c.That( Do( RadioAction.Skip ) == null && Now().Title == "Delta" && host.Control( RadioAction.Skip, 10, default, false, now + .1 ) != null, "skip, but not twice at once" );
		Do( RadioAction.ShuffleOn );
		c.That( Now().Shuffle && Now().Title == "Delta", "shuffle keeps the track" );
		Do( RadioAction.ShuffleOff );

		// Somebody else picks while it plays.
		c.That( Do( RadioAction.Pick, 10, new( 1, 8, 1, null ) ) == null && Now().Title == "Echo", "anyone can change the track" );
		int take = Now().Take, epoch = Now().Epoch;
		host.Publish( 1, List( 9, "Aardvark", "Bravo", "Echo" ), now );
		c.That( Now() is { Title: "Echo", Revision: 9, Index: 2 } && Now().Take == take && Now().Epoch == epoch, "a refreshed library does not interrupt" );
		host.Publish( 1, null, now );
		c.That( Now() is { Slot: 0, Title: "Alpha" } && Now().Take == take + 1 && Now().Note.Contains( "Echo" ), "turning sharing off moves on" );
		c.That( host.State.Shares.Length == 1 && host.Tracks.All( t => t.Slot == 0 ), "and withdraws the titles" );
		host.Publish( 0, null, now );
		c.That( Now() == null && host.State.Notes.Length == 1, "with nobody sharing the music stops and says why" );
		host.Tick( now + 60 );
		c.That( host.State.Notes.Length == 0, "for a while" );

		// Everything unreadable.
		host.Publish( 0, List( 5, "Alpha", "Delta" ), now );
		host.Publish( 1, List( 8, "Bravo", "Echo" ), now );
		Do( RadioAction.Pick, 10, new( 0, 5, 0, null ) );
		int fails = 0;
		for ( ; Now() is { } bad && fails < 50; fails++ ) host.Failed( bad.Slot, bad.Id, bad.Epoch, now );
		c.That( fails == 4 && host.State.Notes.Length == 1, $"four bad tracks, four tries: {fails}" );
		Do( RadioAction.Pick, 10, new( 0, 5, 0, null ) );
		for ( fails = 0; Now() is { } quick && fails < 50; fails++ ) host.Finished( quick.Slot, quick.Id, quick.Epoch, now );
		c.That( fails == 4, $"tracks that end at once count as bad: {fails}" );
		Do( RadioAction.Pick, 10, new( 0, 5, 0, null ) );
		for ( fails = 0; Now() != null && fails < 50; fails++ ) host.Tick( now += RadioHost.LoadLimit + 1 );
		c.That( fails == 4, $"silent players are given up on: {fails}" );
		Do( RadioAction.Pick, 10, new( 0, 5, 0, null ) );
		Feed( 0 );
		var good = Now();
		host.Finished( 0, good.Id, good.Epoch, now );
		var skipped = Now();
		host.Failed( skipped.Slot, skipped.Id, skipped.Epoch, now );
		c.That( Now() is { Title: "Delta" } && Now().Note == "Skipped Bravo", "one bad track is skipped" );
		Do( RadioAction.Pause );
		host.Tick( now += 500 );
		c.That( Now() != null, "a paused track waits" );
		Do( RadioAction.Stop );
		c.That( Now() == null, "stop" );

		// Linking.
		Do( RadioAction.Pick, 10, new( 0, 5, 0, null ) );
		Do( RadioAction.Pick, 12, new( 1, 8, 0, null ) );
		host.Attach( 11 );
		host.Attach( 13 );
		c.That( Now( 11 )?.Id == Now( 10 ).Id && Now( 13 )?.Id == Now( 12 ).Id && Now( 10 ).Id != Now( 12 ).Id, "new speakers join the nearest group" );
		c.That( Do( RadioAction.Unlink, 10 ) == null && Now( 10 ) == null && Now( 11 ).Title == "Alpha", "unlinking the first speaker keeps the music" );
		c.That( Do( RadioAction.Unlink, 11 ) != null && Do( RadioAction.Link, 11 ) != null && Do( RadioAction.Link, 10 ) == null && Now( 10 ).Id == Now( 11 ).Id, "link again" );
		boxes.Remove( 12 );
		host.Tick( now );
		c.That( Now( 13 )?.Cabinets.Length == 1, "a removed speaker leaves the group" );
		boxes.Remove( 13 );
		host.Tick( now );
		c.That( host.State.Groups.Length == 1, "the last one takes the group along" );
		for ( int i = 100; i < 140; i++ ) { boxes[i] = new( i, 0, 0 ); host.Attach( i ); }
		c.That( Now( 10 ).Cabinets.Length == 32, "32 speakers in a group" );
		for ( int i = 0; i < 40; i++ ) { boxes[200 + i] = new( 0, 9000 + i, 0 ); Do( RadioAction.Pick, 200 + i, new( 0, 5, 0, null ) ); }
		c.That( host.State.Groups.Length == 8, "eight groups" );

		// A late joiner gets the state and the lists in any order.
		foreach ( bool listsFirst in new[] { false, true } )
		{
			var shelf = new RadioShelf();
			void Lists() { foreach ( var (slot, list) in host.Libraries ) shelf.Put( slot, RadioManifest.Decode( list.Encode() ) ); }
			if ( listsFirst ) Lists();
			shelf.Follow( host.State.Shares );
			if ( !listsFirst ) { c.That( shelf.Missing && shelf.Tracks.Count == 0, "still missing the lists" ); Lists(); }
			c.That( !shelf.Missing && shelf.Tracks.SequenceEqual( host.Tracks ), $"a late joiner sees the same list, lists first {listsFirst}" );
			shelf.Follow( host.State.Shares.Where( s => s.Slot != 1 ).ToArray() );
			c.That( shelf.Tracks.All( t => t.Slot == 0 ), "titles leave with their owner" );
			shelf.Follow( host.State.Shares );
			c.That( shelf.Missing, "and are not kept" );
		}

		// Private music uses the same rules without frames.
		host = Fresh( true );
		host.Publish( 0, List( 1, "One", "Two" ), now );
		Do( RadioAction.Pick, 10, new( 0, 1, 0, null ) );
		host.Tick( now += 900 );
		var solo = Now();
		host.Finished( 0, solo.Id, solo.Epoch, now );
		c.That( Now()?.Title == "Two", "a private queue needs no frames" );
		host.Cover( 10, new[] { 10, 11, 77 } );
		c.That( Now().Cabinets.SequenceEqual( new[] { 10, 11 } ), "it covers the speakers it replaces" );
	}

	public static void Run( Check c )
	{
		Decoders( c );
		Levels( c );
		Titles( c );
		Order( c );
		Transport( c );
	}
}
