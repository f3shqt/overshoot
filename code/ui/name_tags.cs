using Sandbox.UI;

namespace Overshoot;

/// <summary>Small names over friends. Only positions change per frame, so nothing is rebuilt.</summary>
public sealed class NameTags : Panel
{
	const float Far = 6000;
	readonly Dictionary<Rider, Label> tags = new();

	public override void Tick()
	{
		var session = Session.Current;
		var camera = session?.Camera;
		if ( !session.IsValid() || !camera.IsValid() ) return;
		foreach ( var gone in tags.Keys.Where( r => !r.IsValid() ).ToArray() )
		{
			tags[gone].Delete( true );
			tags.Remove( gone );
		}
		foreach ( var rider in session.Scene.GetAll<Rider>() )
		{
			if ( rider == session.Local || !rider.StockController.IsValid() ) continue;
			if ( !tags.TryGetValue( rider, out var tag ) )
			{
				tags[rider] = tag = new Label();
				tag.AddClass( "tag" );
				AddChild( tag );
			}
			var head = rider.WorldPosition + Vector3.Up * (rider.StockController.CurrentHeight + 14);
			var toward = head - camera.WorldPosition;
			float ahead = Vector3.Dot( toward, camera.WorldRotation.Forward ), distance = toward.Length;
			bool visible = ahead > 8 && distance < Far;
			tag.Style.Display = visible ? DisplayMode.Flex : DisplayMode.None;
			if ( !visible ) continue;
			var name = rider.DisplayName;
			tag.Text = name.Length > 24 ? name[..24] : name;
			var at = camera.PointToScreenNormal( head );
			tag.Style.Left = Length.Fraction( at.x );
			tag.Style.Top = Length.Fraction( at.y );
			tag.Style.Opacity = Math.Clamp( (Far - distance) / 1500, 0, .9f );
		}
	}
}
