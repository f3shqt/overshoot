using Sandbox.UI;

namespace Overshoot;

public sealed class NameTags : Panel
{
	const float MaxDistance = 6000, FadeDistance = 1500, MinDistanceAhead = 8;
	const float HeightAboveHead = 14;
	const float MaxOpacity = .9f;

	readonly FloatingTags<Rider> tags = new( CreateTag );

	public override void Tick()
	{
		var session = Session.Current;
		var camera = session?.Camera;
		if ( !session.IsValid() || !camera.IsValid() ) return;
		tags.RemoveDeparted();
		foreach ( var rider in session.Scene.GetAll<Rider>() )
			if ( rider != session.Local && rider.StockController.IsValid() ) UpdateTag( tags.TagOf( rider, this ), rider, camera );
	}

	static Label CreateTag()
	{
		var tag = new Label();
		tag.AddClass( "tag" );
		return tag;
	}

	static void UpdateTag( Label tag, Rider rider, CameraComponent camera )
	{
		var tagPosition = rider.WorldPosition + Vector3.Up * (rider.StockController.CurrentHeight + HeightAboveHead);
		var fromCamera = tagPosition - camera.WorldPosition;
		float distance = fromCamera.Length;
		bool visible = Vector3.Dot( fromCamera, camera.WorldRotation.Forward ) > MinDistanceAhead && distance < MaxDistance;
		if ( !visible )
		{
			tag.Hide();
			return;
		}
		float opacity = Math.Clamp( (MaxDistance - distance) / FadeDistance, 0, MaxOpacity );
		tag.ShowAt( camera.PointToScreenNormal( tagPosition ), PlayerNames.Shorten( rider.DisplayName ), opacity );
	}
}
