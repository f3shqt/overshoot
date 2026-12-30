using System.IO;
using System.Text;

namespace Overshoot;

/// <summary>One entry of the combined list. The title is all anybody else ever learns about a file.</summary>
internal readonly record struct RadioTrack( int Slot, int Revision, int Index, string Title )
{
	// Titles are unique within one player's list, so this survives a refreshed library.
	internal (int, string) Key => (Slot, Title);

	internal static int Compare( RadioTrack a, RadioTrack b )
	{
		int order = string.Compare( a.Title, b.Title, StringComparison.OrdinalIgnoreCase );
		if ( order == 0 ) order = a.Slot.CompareTo( b.Slot );
		return order != 0 ? order : string.CompareOrdinal( a.Title, b.Title );
	}

	internal static List<RadioTrack> Combine( IEnumerable<KeyValuePair<int, RadioManifest>> libraries )
	{
		var all = new List<RadioTrack>();
		foreach ( var (slot, list) in libraries )
			for ( int i = 0; i < list.Titles.Length; i++ ) all.Add( new( slot, list.Revision, i, list.Titles[i] ) );
		all.Sort( Compare );
		return all;
	}
}

/// <summary>The titles one player shares. The files behind them stay in a separate list on the owner's machine.</summary>
internal sealed class RadioManifest
{
	internal const int MaxTracks = 500, MaxTitle = 80;
	const int MaxBytes = 7 + MaxTracks * (2 + MaxTitle * 3);
	const byte Version = 1;
	internal int Revision { get; }
	internal string[] Titles { get; }

	internal RadioManifest( int revision, IEnumerable<string> titles )
	{
		Revision = revision;
		Titles = titles.ToArray();
	}

	internal static string Clean( string file )
	{
		file ??= "";
		int dot = file.LastIndexOf( '.' );
		return Tidy( dot >= 0 && RadioLimits.Listed( file ) ? file[..dot] : file );
	}

	static string Tidy( string text )
	{
		var kept = new StringBuilder();
		for ( int i = 0; i < text.Length; i++ )
		{
			char c = text[i];
			if ( char.IsWhiteSpace( c ) )
			{
				if ( kept.Length > 0 && kept[^1] != ' ' ) kept.Append( ' ' );
				continue;
			}
			// Controls, invisible marks, text direction overrides and broken surrogates.
			if ( char.IsControl( c ) || c is >= '\u202a' and <= '\u202e' or >= '\u2066' and <= '\u2069' or >= '\u200b' and <= '\u200f' or '\u061c' or '\u2060' or '\ufeff' ) continue;
			if ( char.IsHighSurrogate( c ) && i + 1 < text.Length && char.IsLowSurrogate( text[i + 1] ) )
			{
				kept.Append( c ).Append( text[++i] );
				continue;
			}
			if ( !char.IsSurrogate( c ) ) kept.Append( c );
		}
		var title = Cut( kept.ToString(), MaxTitle );
		return title.Length == 0 ? "Untitled" : title;
	}

	static string Cut( string text, int length )
	{
		if ( text.Length > length ) text = text[..(char.IsHighSurrogate( text[length - 1] ) ? length - 1 : length)];
		return text.Trim();
	}

	/// <summary>One unique title per file. The same song in two formats becomes "Song" and "Song (2)".</summary>
	internal static string[] Name( IEnumerable<string> files )
	{
		var used = new HashSet<string>( StringComparer.Ordinal );
		return files.Select( file =>
		{
			string title = Clean( file ), unique = title;
			for ( int n = 2; !used.Add( unique ); n++ )
			{
				var suffix = $" ({n})";
				unique = Cut( title, MaxTitle - suffix.Length ) + suffix;
			}
			return unique;
		} ).ToArray();
	}

	internal byte[] Encode()
	{
		using var stream = new MemoryStream();
		using var w = new BinaryWriter( stream );
		w.Write( Version );
		w.Write( Revision );
		w.Write( (ushort)Titles.Length );
		foreach ( var title in Titles )
		{
			var bytes = Encoding.UTF8.GetBytes( title );
			w.Write( (ushort)bytes.Length );
			w.Write( bytes );
		}
		w.Flush();
		return stream.ToArray();
	}

	/// <summary>Null for anything a well-behaved player would not have sent.</summary>
	internal static RadioManifest Decode( byte[] data )
	{
		if ( data == null || data.Length < 7 || data.Length > MaxBytes ) return null;
		try
		{
			using var r = new BinaryReader( new MemoryStream( data ) );
			if ( r.ReadByte() != Version ) return null;
			int revision = r.ReadInt32(), count = r.ReadUInt16();
			if ( revision < 1 || count > MaxTracks ) return null;
			var titles = new string[count];
			var used = new HashSet<string>( StringComparer.Ordinal );
			for ( int i = 0; i < count; i++ )
			{
				int length = r.ReadUInt16();
				if ( length is < 1 or > MaxTitle * 3 ) return null;
				var bytes = r.ReadBytes( length );
				if ( bytes.Length != length ) return null;
				titles[i] = Encoding.UTF8.GetString( bytes );
				if ( titles[i] != Tidy( titles[i] ) || !used.Add( titles[i] ) ) return null;
			}
			return r.BaseStream.Position == data.Length ? new( revision, titles ) : null;
		}
		catch ( Exception ) { return null; }
	}
}

/// <summary>A client's copy of everybody's titles. The host's share list decides which of them count,
/// because the titles and that list can arrive in either order.</summary>
internal sealed class RadioShelf
{
	readonly Dictionary<int, RadioManifest> lists = new();
	RadioShare[] shares = Array.Empty<RadioShare>();

	internal void Put( int slot, RadioManifest list )
	{
		if ( slot is >= 0 and < 64 && list != null ) lists[slot] = list;
	}

	internal void Follow( RadioShare[] now )
	{
		foreach ( var old in shares )
			if ( now.All( s => s.Slot != old.Slot ) ) lists.Remove( old.Slot );
		shares = now;
	}

	bool Has( RadioShare share ) => lists.TryGetValue( share.Slot, out var list ) && list.Revision == share.Revision;
	internal bool Missing => shares.Any( s => !Has( s ) );
	internal List<RadioTrack> Tracks => RadioTrack.Combine( shares.Where( Has ).Select( s => new KeyValuePair<int, RadioManifest>( s.Slot, lists[s.Slot] ) ) );

	internal void Clear()
	{
		lists.Clear();
		shares = Array.Empty<RadioShare>();
	}
}
