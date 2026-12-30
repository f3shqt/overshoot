using System.Threading.Tasks;

namespace Overshoot;

/// <summary>The standard s&box body, wearing a player's own outfit.</summary>
public static class Avatar
{
	// The engine dresses only this body. The older Citizen stays undressed.
	const string BodyModel = "models/citizen_human/human.vmdl";

	public static SkinnedModelRenderer Create( GameObject parent, Connection owner )
	{
		var body = Kit.Child( parent, "Avatar", Vector3.Zero, Rotation.Identity ).AddComponent<SkinnedModelRenderer>();
		body.Model = Model.Load( BodyModel );
		Stand( body );
		_ = Dress( body, Outfit( owner ) );
		return body;
	}

	static void Stand( SkinnedModelRenderer body ) => body.Set( "b_grounded", true );

	static async Task Dress( SkinnedModelRenderer body, ClothingContainer outfit )
	{
		var dresser = Dresser.GetOrCreate( body );
		// Everyone collides as the same 72 inch box, so nobody may look taller than they are.
		dresser.ApplyHeightScale = false;
		dresser.UpdateAppearance( outfit );
		await dresser.ApplyAsync( outfit, default );
		// Some skins replace the model, which resets its pose.
		if ( body.IsValid() ) Stand( body );
	}

	static ClothingContainer Outfit( Connection owner )
	{
		bool isLocal = owner == null || owner == Connection.Local;
		return isLocal ? ClothingContainer.CreateFromLocalUser() : ClothingContainer.CreateFromConnection( owner, true );
	}
}
