namespace Overshoot;

internal static class RiderSpawner
{
	public static bool TrySpawn( Session session, Connection owner, int slot )
	{
		using var scope = session.Scene.Push();
		var rider = Create( session, slot );
		if ( session.Online && !FriendsLobby.TryShare( rider.GameObject, owner ) )
		{
			rider.GameObject.Destroy();
			return false;
		}
		session.Bind( rider );
		return true;
	}

	static Rider Create( Session session, int slot )
	{
		var riderObject = new GameObject( true, $"Rider {slot + 1}" ) { NetworkMode = NetworkMode.Never };
		riderObject.WorldPosition = SpawnSearch.Find( session.Course, slot,
			feet => StandingRoom.IsFreeOfRidersAndScenery( session.Scene, feet, session.Bodies() ) );
		riderObject.Tags.Add( "player" );
		var stockController = riderObject.AddComponent<PlayerController>();
		stockController.ThirdPerson = false;
		stockController.ToggleCameraModeButton = "";
		stockController.EyeAngles = new Angles( 0, session.Course.Preset.SpawnYaw, 0 );
		var rider = riderObject.AddComponent<Rider>();
		rider.Slot = slot;
		riderObject.AddComponent<RiderMovement>();
		riderObject.AddComponent<RiderRadio>();
		riderObject.AddComponent<RiderPresence>();
		return rider;
	}
}
