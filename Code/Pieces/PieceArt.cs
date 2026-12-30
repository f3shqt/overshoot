namespace Overshoot;

/// <summary>Models and scene objects for the catalogue. Each shape is made once and shared by every part of its kind.</summary>
public static class PieceArt
{
	/// <summary>The engine's own unlit glass. It takes its colour from the renderer's tint.</summary>
	const string Glass = "materials/dev/primary_white_emissive_trans.vmat";
	static readonly Dictionary<PieceKind, Model> models = new();
	static readonly Dictionary<(PieceKind, bool), Model> lines = new();

	/// <summary>The part's drawn shape without any engine objects.</summary>
	public static Facets Mesh( PieceKind kind ) => PieceShapes.Make( kind );

	/// <summary>Collision is included for structures. The boombox and buggy are imported models.</summary>
	public static Model ModelFor( PieceKind kind )
	{
		if ( models.TryGetValue( kind, out var model ) && model is { IsError: false } ) return model;
		var info = PieceInfo.Of( kind );
		if ( info.Prop ) model = Model.Load( kind == PieceKind.Boombox ? "models/factory/boombox.vmdl" : "models/factory/haul_rover.vmdl" );
		else
		{
			var builder = Model.Builder.AddMesh( Mesh( kind ).Mesh() );
			if ( info.Structure )
				foreach ( var hull in info.Hulls ) builder.AddCollisionHull( hull.ToList() );
			model = builder.Create();
		}
		return models[kind] = model;
	}

	/// <summary>White line work: the outline alone, or the outline with the part's arrows and stripes.</summary>
	static Model LinesFor( PieceKind kind, bool paint )
	{
		if ( lines.TryGetValue( (kind, paint), out var model ) && model is { IsError: false } ) return model;
		return lines[(kind, paint)] = Model.Builder.AddMesh( PieceShapes.Lines( kind, paint ).Mesh( Glass ) ).Create();
	}

	/// <summary>The boombox was modelled facing right. Its speakers belong on +X like everything else in the kit.</summary>
	static Rotation Facing( PieceKind kind ) => kind == PieceKind.Boombox ? Rotation.FromYaw( 90 ) : Rotation.Identity;

	/// <summary>The local scene object for one record. A buggy gets an empty marker because the vehicle is networked.</summary>
	public static GameObject Build( GameObject parent, Piece piece )
	{
		var info = piece.Info;
		var root = Kit.Child( parent, info.Name, piece.Position, piece.Rotation );
		root.Tags.Add( "piece" );
		if ( info.Pad ) root.Tags.Add( "pad" );
		root.AddComponent<PieceTag>().Piece = piece.Id;
		if ( piece.Kind == PieceKind.Buggy ) return root;

		var body = info.Prop ? Kit.Child( root, "Body", Vector3.Zero, Facing( piece.Kind ) ) : root;
		var draw = body.AddComponent<ModelRenderer>();
		draw.Model = ModelFor( piece.Kind );
		if ( info.Pad ) draw.RenderType = ModelRenderer.ShadowRenderType.Off;

		if ( info.Structure )
		{
			var hull = root.AddComponent<ModelCollider>();
			hull.Model = draw.Model;
			hull.Static = true;
			return root;
		}
		// The trigger on a pad is only for aiming. Riders and vehicles test pads against the records.
		var box = root.AddComponent<BoxCollider>();
		box.Center = Vector3.Up * (info.Size.z / 2);
		box.Scale = info.Size;
		box.Static = true;
		box.IsTrigger = info.Pad;
		return root;
	}

	/// <summary>A see-through preview without collision. Use <see cref="PieceGhost"/> on it to place and tint it.</summary>
	public static GameObject Ghost( GameObject parent, PieceKind kind )
	{
		var root = Kit.Child( parent, "Ghost", Vector3.Zero, Rotation.Identity );
		root.AddComponent<PieceGhost>().Setup( kind );
		return root;
	}

	internal static ModelRenderer GlassBody( GameObject root, PieceKind kind )
	{
		var draw = Kit.Child( root, "Glass", Vector3.Zero, Facing( kind ) ).AddComponent<ModelRenderer>();
		draw.Model = ModelFor( kind );
		draw.MaterialOverride = Material.Load( Glass );
		draw.RenderType = ModelRenderer.ShadowRenderType.Off;
		return draw;
	}

	internal static ModelRenderer Outline( GameObject root, PieceKind kind, bool paint )
	{
		var draw = Kit.Child( root, "Outline", Vector3.Zero, Rotation.Identity ).AddComponent<ModelRenderer>();
		draw.Model = LinesFor( kind, paint );
		draw.RenderType = ModelRenderer.ShadowRenderType.Off;
		return draw;
	}

	/// <summary>Make every shape now, so the first part of a kind never hitches.</summary>
	public static void Warm()
	{
		foreach ( var info in PieceInfo.All )
		{
			ModelFor( info.Kind );
			LinesFor( info.Kind, true );
			LinesFor( info.Kind, false );
		}
	}
}
