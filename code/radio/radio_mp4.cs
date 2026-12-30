using System.Buffers.Binary;

namespace Overshoot;

/// <summary>Finds the first playable sound track in an MP4 file. Handles both a single index and the many small
/// ones of a fragmented download. Titles, artwork and other tags are never read.</summary>
internal static class RadioMp4
{
	const int MaxPackets = 2_000_000, MaxNesting = 12;
	const uint BaseOffsetPresent = 1, DescriptionPresent = 2, DurationPresent = 8, SizePresent = 16;
	const uint RunOffsetPresent = 1, FirstFlagsPresent = 4, RunDurationPresent = 0x100, RunSizePresent = 0x200, RunFlagsPresent = 0x400, RunShiftPresent = 0x800;

	readonly record struct Box( string Type, int Start, int End );

	sealed class Track
	{
		internal int Id, Timescale;
		internal long Lead, Length;
		internal RadioCodec Codec;
		internal byte[] Setup;
		internal readonly List<RadioPacket> Packets = new();
	}

	internal static RadioPackets Open( byte[] file )
	{
		var top = Boxes( file, 0, file.Length ).ToArray();
		if ( top.Length == 0 || top[0].Type != "ftyp" ) throw RadioReader.Invalid();
		var movie = top.First( b => b.Type == "moov" );
		var track = Children( file, movie, "trak" ).Select( t => ReadTrack( file, t, MovieTimescale( file, movie ) ) ).FirstOrDefault( t => t != null );
		if ( track == null ) throw RadioReader.Invalid();
		int usualSize = Children( file, movie, "mvex" ).SelectMany( x => Children( file, x, "trex" ) )
			.Where( x => Int( file, x, 4 ) == track.Id ).Select( x => Int( file, x, 16 ) ).FirstOrDefault();
		foreach ( var fragment in top.Where( b => b.Type == "moof" ) )
			foreach ( var part in Children( file, fragment, "traf" ) ) AddFragment( file, fragment, part, track, usualSize );
		if ( track.Packets.Count == 0 ) throw RadioReader.Invalid();
		return new( file, track.Codec, track.Setup, track.Packets ) { Timescale = track.Timescale, Lead = track.Lead, Length = track.Length };
	}

	// ---- Boxes ----

	static IEnumerable<Box> Boxes( byte[] file, int start, int end )
	{
		while ( end - start >= 8 )
		{
			long size = BinaryPrimitives.ReadUInt32BigEndian( file.AsSpan( start ) );
			int header = 8;
			if ( size == 1 && end - start >= 16 )
			{
				size = BinaryPrimitives.ReadInt64BigEndian( file.AsSpan( start + 8 ) );
				header = 16;
			}
			else if ( size == 0 ) size = end - start;
			if ( size < header || size > end - start ) throw RadioReader.Invalid();
			yield return new( Name( file, start + 4 ), start + header, start + (int)size );
			start += (int)size;
		}
	}

	static string Name( byte[] file, int at ) => string.Concat( file.AsSpan( at, 4 ).ToArray().Select( b => (char)b ) );
	static IEnumerable<Box> Children( byte[] file, Box parent, string type ) => Boxes( file, parent.Start, parent.End ).Where( b => b.Type == type );
	static Box? Child( byte[] file, Box? parent, string type )
	{
		if ( parent is not Box box ) return null;
		foreach ( var child in Children( file, box, type ) ) return child;
		return null;
	}

	static int Int( byte[] file, Box box, int offset ) => (int)Unsigned( file, box, offset );
	static uint Unsigned( byte[] file, Box box, int offset )
	{
		if ( offset < 0 || offset > box.End - box.Start - 4 ) throw RadioReader.Invalid();
		return BinaryPrimitives.ReadUInt32BigEndian( file.AsSpan( box.Start + offset ) );
	}

	static long Long( byte[] file, Box box, int offset ) => ((long)Unsigned( file, box, offset ) << 32) | Unsigned( file, box, offset + 4 );
	static bool WideTimes( byte[] file, Box box ) => Unsigned( file, box, 0 ) >> 24 == 1;

	/// <summary>The entries of a table, after checking that all of them fit in the box.</summary>
	static int Count( byte[] file, Box table, int countAt, int entrySize )
	{
		long count = Unsigned( file, table, countAt );
		if ( count > MaxPackets || count * entrySize > table.End - table.Start - countAt - 4 ) throw RadioReader.Invalid();
		return (int)count;
	}

	// ---- One track ----

	static int MovieTimescale( byte[] file, Box movie )
	{
		return Child( file, movie, "mvhd" ) is Box header ? Int( file, header, WideTimes( file, header ) ? 20 : 12 ) : 0;
	}

	static Track ReadTrack( byte[] file, Box box, int movieTimescale )
	{
		var media = Child( file, box, "mdia" );
		var samples = Child( file, Child( file, media, "minf" ), "stbl" );
		if ( Child( file, media, "hdlr" ) is not Box handler || Unsigned( file, handler, 8 ) != 0x736f756e ) return null; // soun
		if ( samples is not Box table || Child( file, table, "stsd" ) is not Box kinds ||
			Child( file, media, "mdhd" ) is not Box clock || Child( file, box, "tkhd" ) is not Box header ) return null;
		var track = new Track
		{
			Id = Int( file, header, WideTimes( file, header ) ? 20 : 12 ),
			Timescale = Int( file, clock, WideTimes( file, clock ) ? 20 : 12 )
		};
		if ( !ReadCodec( file, kinds, track ) ) return null;
		ReadPackets( file, table, track );
		if ( Child( file, Child( file, box, "edts" ), "elst" ) is Box edits ) ReadEdits( file, edits, track, movieTimescale );
		return track;
	}

	static bool ReadCodec( byte[] file, Box kinds, Track track )
	{
		foreach ( var entry in Boxes( file, kinds.Start + 8, kinds.End ) )
		{
			if ( entry.Type is not ("mp4a" or "alac") || entry.End - entry.Start < 28 ) continue;
			// Old QuickTime versions of this entry carry extra fields before the codec's own box.
			int extra = file[entry.Start + 9] switch { 0 => 0, 1 => 16, 2 => 36, _ => throw RadioReader.Invalid() };
			var inner = entry with { Start = entry.Start + 28 + extra };
			bool lossless = entry.Type == "alac";
			track.Codec = lossless ? RadioCodec.AppleLossless : RadioCodec.Aac;
			track.Setup = lossless ? LosslessSetup( file, inner ) : AacSetup( file, inner, MaxNesting );
			return track.Setup != null;
		}
		return false;
	}

	static byte[] LosslessSetup( byte[] file, Box entry )
	{
		return Child( file, entry, "alac" ) is Box setup && setup.End - setup.Start > 4 ? file[(setup.Start + 4)..setup.End] : null;
	}

	static byte[] AacSetup( byte[] file, Box entry, int nesting )
	{
		if ( Child( file, entry, "esds" ) is Box setup ) return DecoderConfig( file, setup.Start + 4, setup.End );
		return nesting > 0 && Child( file, entry, "wave" ) is Box wrapper ? AacSetup( file, wrapper, nesting - 1 ) : null;
	}

	/// <summary>Descriptors nest inside each other: stream (3), decoder (4), and the setup itself (5).</summary>
	static byte[] DecoderConfig( byte[] file, int at, int end )
	{
		const int StreamTag = 3, DecoderTag = 4, SetupTag = 5, MpegAudio = 0x40, Mpeg2Lc = 0x67;
		while ( at < end )
		{
			int tag = file[at++], size = 0;
			for ( bool more = true; more; at++ )
			{
				if ( at >= end || size > file.Length >> 7 ) throw RadioReader.Invalid();
				size = (size << 7) | (file[at] & 127);
				more = file[at] > 127;
			}
			if ( size > end - at ) throw RadioReader.Invalid();
			switch ( tag )
			{
				case StreamTag when size >= 3:
					int flags = file[at + 2];
					at += 3 + ((flags & 128) != 0 ? 2 : 0) + ((flags & 32) != 0 ? 2 : 0);
					if ( (flags & 64) != 0 ) throw RadioReader.Invalid();
					break;
				case DecoderTag when size >= 13:
					if ( file[at] is not (MpegAudio or Mpeg2Lc) ) return null;
					at += 13;
					break;
				case SetupTag: return file[at..(at + size)];
				default: at += size; break;
			}
		}
		return null;
	}

	/// <summary>The first edit that plays something says where the music starts and how long it is.</summary>
	static void ReadEdits( byte[] file, Box edits, Track track, int movieTimescale )
	{
		bool wide = WideTimes( file, edits );
		int entrySize = wide ? 20 : 12, count = Count( file, edits, 4, entrySize );
		for ( int i = 0; i < count; i++ )
		{
			int at = 8 + i * entrySize;
			long length = wide ? Long( file, edits, at ) : Unsigned( file, edits, at );
			long lead = wide ? Long( file, edits, at + 8 ) : Int( file, edits, at + 4 );
			if ( lead < 0 ) continue;
			track.Lead = lead;
			if ( count == 1 && movieTimescale > 0 ) track.Length = (long)(length * (double)track.Timescale / movieTimescale);
			return;
		}
	}

	// ---- Packets ----

	static void ReadPackets( byte[] file, Box table, Track track )
	{
		if ( Child( file, table, "stsz" ) is not Box sizes || Child( file, table, "stsc" ) is not Box layout ) return;
		bool wide = Child( file, table, "co64" ) != null;
		if ( (Child( file, table, "co64" ) ?? Child( file, table, "stco" )) is not Box chunks ) return;

		int same = Int( file, sizes, 4 ), left = Count( file, sizes, 8, same == 0 ? 4 : 0 ), packet = 0;
		int chunkCount = Count( file, chunks, 4, wide ? 8 : 4 ), layouts = Count( file, layout, 4, 12 );
		int run = -1, perChunk = 0;
		for ( int chunk = 0; chunk < chunkCount && left > 0; chunk++ )
		{
			while ( run + 1 < layouts && Unsigned( file, layout, 8 + (run + 1) * 12 ) <= chunk + 1 ) perChunk = Int( file, layout, 12 + ++run * 12 );
			long at = wide ? Long( file, chunks, 8 + chunk * 8 ) : Unsigned( file, chunks, 8 + chunk * 4 );
			for ( int i = 0; i < perChunk && left > 0; i++, left--, packet++ ) at = Add( file, track, at, same != 0 ? same : Int( file, sizes, 12 + packet * 4 ) );
		}
		if ( left > 0 ) throw RadioReader.Invalid();
	}

	static long Add( byte[] file, Track track, long at, int size )
	{
		if ( size < 0 || at < 0 || at > file.Length - size || track.Packets.Count >= MaxPackets ) throw RadioReader.Invalid();
		track.Packets.Add( new( (int)at, size ) );
		return at + size;
	}

	static void AddFragment( byte[] file, Box fragment, Box part, Track track, int usualSize )
	{
		const int FragmentHeader = 8;
		if ( Child( file, part, "tfhd" ) is not Box header || Int( file, header, 4 ) != track.Id ) return;
		uint flags = Unsigned( file, header, 0 );
		int field = 8;
		long start = fragment.Start - FragmentHeader;
		if ( (flags & BaseOffsetPresent) != 0 ) { start = Long( file, header, field ); field += 8; }
		if ( (flags & DescriptionPresent) != 0 ) field += 4;
		if ( (flags & DurationPresent) != 0 ) field += 4;
		if ( (flags & SizePresent) != 0 ) usualSize = Int( file, header, field );
		long at = start;
		foreach ( var run in Children( file, part, "trun" ) ) at = AddRun( file, run, track, start, at, usualSize );
	}

	static long AddRun( byte[] file, Box run, Track track, long start, long at, int usualSize )
	{
		uint flags = Unsigned( file, run, 0 );
		int Width( uint flag ) => (flags & flag) != 0 ? 4 : 0;
		int entrySize = Width( RunDurationPresent ) + Width( RunSizePresent ) + Width( RunFlagsPresent ) + Width( RunShiftPresent );
		int entries = 8 + Width( RunOffsetPresent ) + Width( FirstFlagsPresent );
		if ( (flags & RunOffsetPresent) != 0 ) at = start + Int( file, run, 8 );
		int count = Count( file, run, 4, entrySize );
		for ( int i = 0; i < count; i++ )
		{
			bool listed = (flags & RunSizePresent) != 0;
			at = Add( file, track, at, listed ? Int( file, run, entries + i * entrySize + Width( RunDurationPresent ) ) : usualSize );
		}
		return at;
	}
}
