namespace Overshoot;

public sealed partial class Session
{
	GuestHost guests;

	internal GuestHost Guests => guests ??= new( this );

	bool Component.INetworkListener.AcceptConnection( Connection connection, ref string reason )
	{
		if ( connection == Connection.Local || Guests.RefusalOrNull() is not { } refusal ) return true;
		reason = refusal;
		return false;
	}

	void Component.INetworkListener.OnActive( Connection connection ) => Guests.FindOrWelcome( connection );
	void Component.INetworkListener.OnDisconnected( Connection connection ) => Guests.Left( connection );
}
