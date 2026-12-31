namespace Overshoot;

public static class PieceArt
{
	/// <summary>The engine's own unlit glass. It takes its colour from the renderer's tint.</summary>
	const string Glass = "materials/dev/primary_white_emissive_trans.vmat";
	const string BoomboxModel = "models/factory/boombox.vmdl";

	static readonly Dictionary<PieceKind, Model> models = new();
	static readonly Dictionary<(PieceKind Kind, bool WithMarkings), Model> outlines = new();

	/// <summary>Makes every model now, so the first part of a kind never hitches.</summary>
	public static void Warm()
	{
		foreach ( var info in PieceInfo.All )
		{
			ModelFor( info.Kind );
			OutlineModelFor( info.Kind, true );
			OutlineModelFor( info.Kind, false );
		}
	}

	static Model ModelFor( PieceKind kind )
	{
		if ( IsLoaded( models, kind, out var model ) ) return model;
		var info = PieceInfo.Of( kind );
		return models[kind] = info.IsProp ? Model.Load( BoomboxModel ) : BuildModel( info );
	}

	static Model BuildModel( PieceInfo info )
	{
		var builder = Model.Builder.AddMesh( PieceShapes.FacetsOf( info.Kind ).Mesh() );
		if ( info.IsStructure )
			foreach ( var hull in info.Hulls ) builder.AddCollisionHull( hull.ToList() );
		return builder.Create();
	}

	static Model OutlineModelFor( PieceKind kind, bool withMarkings )
	{
		if ( IsLoaded( outlines, (kind, withMarkings), out var model ) ) return model;
		var facets = withMarkings ? PieceOutline.EdgesAndMarkings( kind ) : PieceOutline.Edges( kind );
		return outlines[(kind, withMarkings)] = Model.Builder.AddMesh( facets.Mesh( Glass ) ).Create();
	}

	static bool IsLoaded<TKey>( Dictionary<TKey, Model> cache, TKey key, out Model model ) =>
		cache.TryGetValue( key, out model ) && model is { IsError: false };

	/// <summary>The boombox was modelled facing right. Its speakers belong on +X like everything else in the kit.</summary>
	static Rotation ModelRotation( PieceKind kind ) => kind == PieceKind.Boombox ? Rotation.FromYaw( 90 ) : Rotation.Identity;

	public static GameObject Build( GameObject parent, Piece piece )
	{
		var info = piece.Info;
		var root = Kit.Child( parent, info.Name, piece.Position, piece.Rotation );
		root.Tags.Add( "piece" );
		if ( info.IsPad ) root.Tags.Add( "pad" );
		root.AddComponent<PieceTag>().Piece = piece.Id;

		var body = info.IsProp ? Kit.Child( root, "Body", Vector3.Zero, ModelRotation( piece.Kind ) ) : root;
		var renderer = body.AddComponent<ModelRenderer>();
		renderer.Model = ModelFor( piece.Kind );
		if ( info.IsPad ) renderer.RenderType = ModelRenderer.ShadowRenderType.Off;

		if ( info.IsStructure ) AddModelCollider( root, renderer.Model );
		else AddBoxCollider( root, info );
		return root;
	}

	static void AddModelCollider( GameObject root, Model model )
	{
		var collider = root.AddComponent<ModelCollider>();
		collider.Model = model;
		collider.Static = true;
	}

	static void AddBoxCollider( GameObject root, PieceInfo info )
	{
		var collider = root.AddComponent<BoxCollider>();
		collider.Center = Vector3.Up * (info.Size.z / 2);
		collider.Scale = info.Size;
		collider.Static = true;
		// The trigger on a pad is only for aiming. Riders test pads against the records.
		collider.IsTrigger = info.IsPad;
	}

	public static GameObject Ghost( GameObject parent, PieceKind kind )
	{
		var root = Kit.Child( parent, "Ghost", Vector3.Zero, Rotation.Identity );
		root.AddComponent<PieceGhost>().Setup( kind );
		return root;
	}

	internal static ModelRenderer GlassBody( GameObject root, PieceKind kind )
	{
		var renderer = AddShadowlessChild( root, "Glass", ModelRotation( kind ), ModelFor( kind ) );
		renderer.MaterialOverride = Material.Load( Glass );
		return renderer;
	}

	internal static ModelRenderer Outline( GameObject root, PieceKind kind, bool withMarkings ) =>
		AddShadowlessChild( root, "Outline", Rotation.Identity, OutlineModelFor( kind, withMarkings ) );

	static ModelRenderer AddShadowlessChild( GameObject root, string name, Rotation rotation, Model model )
	{
		var renderer = Kit.Child( root, name, Vector3.Zero, rotation ).AddComponent<ModelRenderer>();
		renderer.Model = model;
		renderer.RenderType = ModelRenderer.ShadowRenderType.Off;
		return renderer;
	}
}
