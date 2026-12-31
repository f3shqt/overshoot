using System.IO;
using System.Text;

namespace Overshoot;

internal readonly record struct RadioTrack( int Slot, int Revision, int Index, string Title )
{
	/// <summary>Survives a refreshed library, because titles are unique within one.</summary>
	internal (int, string) Key => (Slot, Title);

	internal static int Compare( RadioTrack a, RadioTrack b )
	{
		int order = string.Compare( a.Title, b.Title, StringComparison.OrdinalIgnoreCase );
		if ( order == 0 ) order = a.Slot.CompareTo( b.Slot );
		return order != 0 ? order : string.CompareOrdinal( a.Title, b.Title );
	}

	internal static List<RadioTrack> Combine( IEnumerable<KeyValuePair<int, RadioManifest>> libraries )
	{
		var tracks = libraries.SelectMany( library => library.Value.TracksOf( library.Key ) ).ToList();
		tracks.Sort( Compare );
		return tracks;
	}
}

/// <summary>The titles in one player's library. The file names never leave the owner's machine.</summary>
internal sealed class RadioManifest
{
	internal const int MaxTracks = 500;
	const int MaxTitleLength = 80, MaxTitleBytes = MaxTitleLength * 3;
	const int HeaderBytes = sizeof( byte ) + sizeof( int ) + sizeof( ushort );
	const int MaxBytes = HeaderBytes + MaxTracks * (sizeof( ushort ) + MaxTitleBytes);
	const byte FormatVersion = 1;

	internal int Revision { get; }
	internal string[] Titles { get; }

	internal RadioManifest( int revision, IEnumerable<string> titles )
	{
		Revision = revision;
		Titles = titles.ToArray();
	}

	internal bool HasIndex( int index ) => index >= 0 && index < Titles.Length;

	internal IEnumerable<RadioTrack> TracksOf( int slot ) =>
		Titles.Select( ( title, index ) => new RadioTrack( slot, Revision, index, title ) );

	internal static IEnumerable<string> UniqueTitles( IEnumerable<string> files )
	{
		var used = new HashSet<string>( StringComparer.Ordinal );
		foreach ( var file in files )
		{
			string title = TitleOf( file ), unique = title;
			for ( int copy = 2; !used.Add( unique ); copy++ )
			{
				var suffix = $" ({copy})";
				unique = Shorten( title, MaxTitleLength - suffix.Length ) + suffix;
			}
			yield return unique;
		}
	}

	static string TitleOf( string file ) => Sanitize( RadioLimits.Listed( file ) ? file[..file.LastIndexOf( '.' )] : file );

	static string Sanitize( string text )
	{
		var kept = new StringBuilder();
		for ( int i = 0; i < text.Length; i++ )
		{
			char c = text[i];
			if ( char.IsWhiteSpace( c ) )
			{
				if ( kept.Length > 0 && kept[^1] != ' ' ) kept.Append( ' ' );
			}
			else if ( char.IsSurrogatePair( text, i ) ) kept.Append( c ).Append( text[++i] );
			else if ( !char.IsSurrogate( c ) && !char.IsControl( c ) && !IsInvisible( c ) ) kept.Append( c );
		}
		var title = Shorten( kept.ToString(), MaxTitleLength );
		return title.Length == 0 ? "Untitled" : title;
	}

	static bool IsInvisible( char c )
	{
		bool isZeroWidth = c is >= '\u200b' and <= '\u200f' or '\u2060' or '\ufeff';
		bool overridesTextDirection = c is >= '\u202a' and <= '\u202e' or >= '\u2066' and <= '\u2069' or '\u061c';
		return isZeroWidth || overridesTextDirection;
	}

	static string Shorten( string text, int maxLength )
	{
		if ( text.Length <= maxLength ) return text.Trim();
		bool cutsPairInHalf = char.IsHighSurrogate( text[maxLength - 1] );
		return text[..(cutsPairInHalf ? maxLength - 1 : maxLength)].Trim();
	}

	internal byte[] Encode()
	{
		using var stream = new MemoryStream();
		using var writer = new BinaryWriter( stream );
		writer.Write( FormatVersion );
		writer.Write( Revision );
		writer.Write( (ushort)Titles.Length );
		foreach ( var title in Titles )
		{
			var bytes = Encoding.UTF8.GetBytes( title );
			writer.Write( (ushort)bytes.Length );
			writer.Write( bytes );
		}
		writer.Flush();
		return stream.ToArray();
	}

	internal static RadioManifest DecodeOrNull( byte[] data )
	{
		if ( data == null || data.Length is < HeaderBytes or > MaxBytes ) return null;
		try
		{
			using var reader = new BinaryReader( new MemoryStream( data ) );
			if ( reader.ReadByte() != FormatVersion ) return null;
			int revision = reader.ReadInt32(), count = reader.ReadUInt16();
			if ( revision < 1 || count > MaxTracks ) return null;
			var titles = new string[count];
			var used = new HashSet<string>( StringComparer.Ordinal );
			for ( int i = 0; i < count; i++ )
			{
				titles[i] = ReadTitleOrNull( reader );
				if ( titles[i] == null || !used.Add( titles[i] ) ) return null;
			}
			bool readEverything = reader.BaseStream.Position == data.Length;
			return readEverything ? new( revision, titles ) : null;
		}
		catch ( Exception ) { return null; }
	}

	static string ReadTitleOrNull( BinaryReader reader )
	{
		int length = reader.ReadUInt16();
		if ( length is < 1 or > MaxTitleBytes ) return null;
		var bytes = reader.ReadBytes( length );
		if ( bytes.Length != length ) return null;
		string title = Encoding.UTF8.GetString( bytes );
		return title == Sanitize( title ) ? title : null;
	}
}

/// <summary>This machine's copy of everybody's titles. The host's shares decide which of them count, because titles
/// and shares can arrive in either order.</summary>
internal sealed class RadioShelf
{
	const int MaxSlots = 64;

	readonly Dictionary<int, RadioManifest> libraries = new();
	RadioShare[] shares = Array.Empty<RadioShare>();

	internal bool IsIncomplete => !shares.All( Has );

	internal List<RadioTrack> Tracks =>
		RadioTrack.Combine( shares.Where( Has ).Select( s => new KeyValuePair<int, RadioManifest>( s.Slot, libraries[s.Slot] ) ) );

	bool Has( RadioShare share ) => libraries.TryGetValue( share.Slot, out var library ) && library.Revision == share.Revision;

	internal void Put( int slot, RadioManifest library )
	{
		if ( slot is >= 0 and < MaxSlots && library != null ) libraries[slot] = library;
	}

	internal void Follow( RadioShare[] newShares )
	{
		foreach ( var old in shares )
			if ( newShares.All( s => s.Slot != old.Slot ) ) libraries.Remove( old.Slot );
		shares = newShares;
	}

	internal void Clear()
	{
		libraries.Clear();
		shares = Array.Empty<RadioShare>();
	}
}
