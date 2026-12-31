namespace Overshoot;

internal sealed class CameraLoan
{
	readonly CameraComponent camera;
	readonly float originalFieldOfView;
	readonly CameraComponent.Axis originalFovAxis;
	readonly Fog fog;
	readonly Vector2 originalFogRange;
	Vector2 pushedFogRange;

	public CameraLoan( CameraComponent camera )
	{
		this.camera = camera;
		originalFieldOfView = camera.FieldOfView;
		originalFovAxis = camera.FovAxis;
		fog = camera.GetComponent<Fog>();
		if ( fog.IsValid() ) pushedFogRange = originalFogRange = fog.DistanceRange;
	}

	public bool HasCamera => camera.IsValid();
	public bool IsOf( CameraComponent other ) => camera == other;

	public void PushFogAway( float distance )
	{
		if ( fog.IsValid() ) fog.DistanceRange = pushedFogRange = originalFogRange + new Vector2( 1, 1 ) * distance;
	}

	public void GiveBackFog()
	{
		if ( !fog.IsValid() ) return;
		bool replacedByNewWorld = fog.DistanceRange != pushedFogRange;
		if ( !replacedByNewWorld ) fog.DistanceRange = originalFogRange;
	}

	public void GiveBackView()
	{
		if ( !camera.IsValid() ) return;
		camera.FieldOfView = originalFieldOfView;
		camera.FovAxis = originalFovAxis;
	}
}
