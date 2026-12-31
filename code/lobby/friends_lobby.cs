using Sandbox.Network;

namespace Overshoot;

internal static class FriendsLobby
{
	public static bool IsClosed => !Networking.IsActive && !Networking.IsConnecting;

	public static bool TryOpen()
	{
		if ( Networking.IsActive ) return true;
		try
		{
			// The platform can supply a launch cap that takes precedence over LobbyConfig.
			LaunchArguments.MaxPlayers = Session.Capacity;
			Networking.CreateLobby( new LobbyConfig
			{
				MaxPlayers = Session.Capacity,
				Privacy = LobbyPrivacy.FriendsOnly,
				Hidden = true,
				DestroyWhenHostLeaves = true,
				Name = "Overshoot"
			} );
			return true;
		}
		catch ( Exception ) { return false; }
	}

	public static bool TryShare( GameObject target, Connection owner ) => target.Network.Active || target.NetworkSpawn( new NetworkSpawnOptions
	{
		StartEnabled = true,
		Owner = owner,
		OwnerTransfer = OwnerTransfer.Fixed,
		OrphanedMode = NetworkOrphaned.Destroy
	} );
}
