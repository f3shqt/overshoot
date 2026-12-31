using Sandbox.UI;

namespace Overshoot;

public sealed class NameTags : Panel
{
	const float MaxDistance = 6000, FadeDistance = 1500, MinDistanceAhead = 8;
	const float HeightAboveHead = 14;
	const float MaxOpacity = .9f;

	readonly Dictionary<Rider, Label> tags = new();

	public override void Tick()
	{
		var session = Session.Current;
		var camera = session?.Camera;
		if ( !session.IsValid() || !camera.IsValid() ) return;
		RemoveTagsOfDepartedRiders();
		foreach ( var rider in session.Scene.GetAll<Rider>() )
			if ( rider != session.Local && rider.StockController.IsValid() ) UpdateTag( TagOf( rider ), rider, camera );
	}

	void RemoveTagsOfDepartedRiders()
	{
		foreach ( var departed in tags.Keys.Where( rider => !rider.IsValid() ).ToArray() )
		{
			tags[departed].Delete( true );
			tags.Remove( departed );
		}
	}

	Label TagOf( Rider rider )
	{
		if ( tags.TryGetValue( rider, out var existing ) ) return existing;
		var tag = new Label();
		tag.AddClass( "tag" );
		AddChild( tag );
		tags[rider] = tag;
		return tag;
	}

	static void UpdateTag( Label tag, Rider rider, CameraComponent camera )
	{
		var tagPosition = rider.WorldPosition + Vector3.Up * (rider.StockController.CurrentHeight + HeightAboveHead);
		var fromCamera = tagPosition - camera.WorldPosition;
		float distance = fromCamera.Length;
		bool visible = Vector3.Dot( fromCamera, camera.WorldRotation.Forward ) > MinDistanceAhead && distance < MaxDistance;
		tag.Style.Display = visible ? DisplayMode.Flex : DisplayMode.None;
		if ( !visible ) return;
		tag.Text = PlayerNames.Shorten( rider.DisplayName );
		var screenPosition = camera.PointToScreenNormal( tagPosition );
		tag.Style.Left = Length.Fraction( screenPosition.x );
		tag.Style.Top = Length.Fraction( screenPosition.y );
		tag.Style.Opacity = Math.Clamp( (MaxDistance - distance) / FadeDistance, 0, MaxOpacity );
	}
}
