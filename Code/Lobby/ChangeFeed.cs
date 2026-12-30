namespace Overshoot;

/// <summary>Puts the host's numbered changes back in order on a client. Holds whatever arrives before the snapshot
/// and knows when something is missing. No networking in here.</summary>
public sealed class ChangeFeed
{
	const int MaxWaiting = 4096;
	readonly Dictionary<int, byte[]> waiting = new();
	int heard;
	/// <summary>The last revision this machine has applied.</summary>
	public int Revision { get; private set; }
	/// <summary>False until a snapshot arrived, and again once a hole can only be filled by another.</summary>
	public bool Synced { get; private set; }
	public int Waiting => waiting.Count;
	/// <summary>A later change is known to exist but the next one is not here.</summary>
	public bool Missing => Synced && heard > Revision && !waiting.ContainsKey( Revision + 1 );

	public void Receive( int revision, byte[] change )
	{
		if ( change == null || Synced && revision <= Revision ) return;
		// Someone stuck on loading for this long starts over with a new snapshot.
		if ( waiting.Count >= MaxWaiting ) { waiting.Clear(); Synced = false; }
		waiting.TryAdd( revision, change );
		Hear( revision );
	}

	/// <summary>The host's current revision. Without this a lost final change would go unnoticed.</summary>
	public void Hear( int revision ) => heard = Math.Max( heard, revision );

	public void Snapshot( int revision )
	{
		Revision = revision;
		Synced = true;
		foreach ( int old in waiting.Keys.Where( r => r <= revision ).ToArray() ) waiting.Remove( old );
	}

	/// <summary>The next change in order, if it is here. The revision moves on before the caller applies it.</summary>
	public bool Next( out byte[] change )
	{
		change = null;
		if ( !Synced || !waiting.Remove( Revision + 1, out change ) ) return false;
		Revision++;
		return true;
	}

	/// <summary>A change could not be read. Only a snapshot helps now.</summary>
	public void Lose() => Synced = false;
}

/// <summary>Splits a snapshot into messages and joins them again in any order.</summary>
public sealed class Parcel
{
	public const int ChunkSize = 16 * 1024;
	const int MaxChunks = Blob.MaxPacked / ChunkSize + 1;
	int transfer = -1, got;
	byte[][] parts;

	public static byte[][] Split( byte[] data )
	{
		var chunks = new byte[Math.Max( 1, (data.Length + ChunkSize - 1) / ChunkSize )][];
		for ( int i = 0; i < chunks.Length; i++ ) chunks[i] = data.AsSpan( i * ChunkSize, Math.Min( ChunkSize, data.Length - i * ChunkSize ) ).ToArray();
		return chunks;
	}

	/// <summary>The joined bytes once every part of the newest transfer is here, otherwise null.</summary>
	public byte[] Add( int id, int index, int count, byte[] data )
	{
		if ( data == null || data.Length > ChunkSize || count is < 1 or > MaxChunks || (uint)index >= count || id < transfer ) return null;
		if ( id > transfer )
		{
			transfer = id;
			parts = new byte[count][];
			got = 0;
		}
		if ( parts == null || parts.Length != count || parts[index] != null ) return null;
		parts[index] = data;
		if ( ++got < count ) return null;
		var whole = new byte[parts.Sum( p => p.Length )];
		int at = 0;
		foreach ( var part in parts ) { part.CopyTo( whole, at ); at += part.Length; }
		parts = null;
		return whole;
	}
}

/// <summary>A generous limit on how often one player may ask for something.</summary>
public sealed class Allowance
{
	readonly float perSecond, burst;
	float left;
	double last = double.MinValue;

	public Allowance( float perSecond, float burst )
	{
		this.perSecond = perSecond;
		this.burst = left = burst;
	}

	public bool Take( double now )
	{
		if ( last != double.MinValue ) left = MathF.Min( burst, left + (float)Math.Max( 0, now - last ) * perSecond );
		last = now;
		if ( left < 1 ) return false;
		left--;
		return true;
	}
}
