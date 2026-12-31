namespace Overshoot;

/// <summary>The remote in the local player's hand while they walk about with it. It trails the view a little.</summary>
public sealed class HeldRemote : Component
{
	/// <summary>Small and close, so it never pokes into a wall.</summary>
	const float Size = .45f;
	static readonly Vector3 HoldAt = new( 8.5f, -3.9f, -3 );
	static readonly Rotation Hold = new Angles( -34, 9, 0 ).ToRotation();
	const float CatchUpRate = 16, Trail = .3f, KickRate = 14, KickBack = .5f;

	static readonly Dictionary<bool, Model> models = new();
	GameObject held;
	ModelRenderer body;
	SkinnedModelRenderer hand;
	Rotation trailing;
	float kick;
	bool wasDeleting;

	static bool Shown => Builder.Current is { EditTool: true } && !BuildView.Overhead && Session.Current is { Playing: true } session
		&& session.Camera.IsValid() && session.Local?.Controller.ThirdPerson == false;

	protected override void OnUpdate()
	{
		if ( !Shown )
		{
			if ( held.IsValid() ) held.Enabled = false;
			return;
		}
		var view = Session.Current.Camera.WorldRotation;
		if ( !held.IsValid() ) Create( Session.Current.Camera.GameObject );
		if ( !held.Enabled )
		{
			held.Enabled = true;
			RemoteHand.Grip( hand );
			trailing = view;
		}
		bool deleting = Builder.Current.Deleting;
		if ( deleting != wasDeleting || Session.Current.Control && Input.Pressed( "Attack1" ) ) kick = 1;
		wasDeleting = deleting;
		body.Model = ModelFor( deleting );

		kick *= MathF.Exp( -KickRate * Time.Delta );
		trailing = Rotation.Slerp( trailing, view, 1 - MathF.Exp( -CatchUpRate * Time.Delta ) );
		var lag = Rotation.Slerp( Rotation.Identity, view.Inverse * trailing, Trail );
		held.LocalRotation = lag * Hold;
		held.LocalPosition = lag * HoldAt + Vector3.Backward * (kick * KickBack);
	}

	protected override void OnDestroy()
	{
		if ( held.IsValid() ) held.Destroy();
	}

	void Create( GameObject camera )
	{
		held = Kit.Child( camera, "Remote", HoldAt, Hold );
		held.LocalScale = Size;
		held.Enabled = false;
		body = held.AddComponent<ModelRenderer>();
		body.RenderType = ModelRenderer.ShadowRenderType.Off;
		hand = RemoteHand.Create( held );
	}

	static Model ModelFor( bool deleting )
	{
		if ( models.TryGetValue( deleting, out var model ) && model.IsValid() ) return model;
		return models[deleting] = Model.Builder.AddMesh( RemoteShape.Make( deleting ).Mesh() ).Create();
	}
}
