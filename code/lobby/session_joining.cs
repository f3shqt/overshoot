namespace Overshoot;

public sealed partial class Session
{
	const float JoinTimeoutSeconds = 45, ChunkTimeoutSeconds = 30;

	internal JoinedWorld Joined { get; private set; }

	void Join()
	{
		AtTitle = false;
		Busy = Online = true;
		Status = "Joining your friends…";
		connectionTimeout = JoinTimeoutSeconds;
		Joined = new( this );
	}

	void AdvanceJoining()
	{
		if ( Link.IsValid() || TryFindLink() ) Joined?.AdvanceJoining();
	}

	bool TryFindLink()
	{
		Link = Scene.GetAll<Link>().FirstOrDefault();
		if ( !Link.IsValid() ) return false;
		WorldName = Link.World;
		return true;
	}

	internal void ShowDownloadProgress( WorldChunk chunk )
	{
		connectionTimeout = ChunkTimeoutSeconds;
		Status = $"Loading the world…  {100 * (chunk.Index + 1) / Math.Max( 1, chunk.Count )}%";
	}
}
