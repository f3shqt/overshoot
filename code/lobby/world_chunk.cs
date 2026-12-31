namespace Overshoot;

public readonly record struct WorldChunk( int Transfer, int Index, int Count, byte[] Data )
{
	public const int MaxBytes = 16 * 1024;
	const int MaxCount = Blob.MaxPackedBytes / MaxBytes + 1;

	public bool IsValid => Data != null && Data.Length <= MaxBytes && Count is >= 1 and <= MaxCount && Index >= 0 && Index < Count;

	public static WorldChunk[] Split( int transfer, byte[] whole )
	{
		int count = Math.Max( 1, (whole.Length + MaxBytes - 1) / MaxBytes );
		return Enumerable.Range( 0, count ).Select( index => new WorldChunk( transfer, index, count, SliceOf( whole, index ) ) ).ToArray();
	}

	static byte[] SliceOf( byte[] whole, int index )
	{
		int start = index * MaxBytes;
		return whole.AsSpan( start, Math.Min( MaxBytes, whole.Length - start ) ).ToArray();
	}
}

public sealed class WorldChunkJoiner
{
	int newestTransfer = -1;
	int receivedCount;
	byte[][] parts;

	public bool TryComplete( WorldChunk chunk, out byte[] whole )
	{
		whole = null;
		if ( !chunk.IsValid || chunk.Transfer < newestTransfer ) return false;
		if ( chunk.Transfer > newestTransfer ) StartTransfer( chunk );
		if ( parts == null || parts.Length != chunk.Count || parts[chunk.Index] != null ) return false;
		parts[chunk.Index] = chunk.Data;
		receivedCount++;
		if ( receivedCount < chunk.Count ) return false;
		whole = Join( parts );
		parts = null;
		return true;
	}

	static byte[] Join( byte[][] parts )
	{
		var whole = new byte[parts.Sum( part => part.Length )];
		int start = 0;
		foreach ( var part in parts )
		{
			part.CopyTo( whole, start );
			start += part.Length;
		}
		return whole;
	}

	void StartTransfer( WorldChunk chunk )
	{
		newestTransfer = chunk.Transfer;
		parts = new byte[chunk.Count][];
		receivedCount = 0;
	}
}
