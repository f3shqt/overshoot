namespace Overshoot;

public sealed partial class PresenceView
{
	const float PreviewSlideRate = 22, MaxPreviewSlide = 400;
	const float FadedStrength = .35f, FadingStrength = .65f;
	const float PreviewBodyAlpha = .42f, BoundsBodyAlpha = .3f, OutlineAlpha = .95f;
	const float FlashSeconds = .45f, FlashBodyAlpha = .55f, FlashScale = 1.006f;
	const int MaxFlashes = PresenceState.MaxParts * 2;
	// A hair larger than the local player's own outline, which may be on the same part.
	const float HeldOutlineScale = 1.012f;
	const int BrushSides = 48;
	const float BrushAlpha = .95f, BrushHeightAboveGround = 3;

	readonly List<GlassPart> previewParts = new();
	readonly Dictionary<int, ModelRenderer> heldOutlines = new();
	readonly List<(GlassPart Part, float SecondsLeft)> flashes = new();
	readonly Vector3[] brushCircle = new Vector3[BrushSides + 1];
	GlassPart boundsBlock;
	Stroke brushRing;

	void UpdatePreview( PartsPreview preview )
	{
		float strength = FadedStrength + FadingStrength * presence;
		for ( int i = 0; i < preview.Parts.Length; i++ ) UpdatePreviewPart( i, preview.Parts[i], strength );
		foreach ( var unused in previewParts.Skip( preview.Parts.Length ) ) unused.Root.Enabled = false;

		if ( preview.BoundsInstead is BBox bounds ) ShowBounds( bounds, strength );
		else if ( boundsBlock != null ) boundsBlock.Root.Enabled = false;
	}

	void UpdatePreviewPart( int index, Piece piece, float strength )
	{
		bool isNew = index >= previewParts.Count || previewParts[index].Kind != piece.Kind;
		if ( isNew ) ReplacePreviewPart( index, piece.Kind );
		var part = previewParts[index];
		var root = part.Root;
		bool jump = isNew || !root.Enabled || (root.WorldPosition - piece.Position).Length > MaxPreviewSlide;
		float slideShare = Easing.ShareCovered( PreviewSlideRate, Time.Delta );
		root.Enabled = true;
		root.WorldPosition = jump ? piece.Position : Vector3.Lerp( root.WorldPosition, piece.Position, slideShare );
		root.WorldRotation = jump ? piece.Rotation : Rotation.Slerp( root.WorldRotation, piece.Rotation, slideShare );
		part.TintAsPreview( colour, PreviewBodyAlpha * strength, OutlineAlpha * strength );
	}

	void ReplacePreviewPart( int index, PieceKind kind )
	{
		if ( index < previewParts.Count )
		{
			previewParts[index].Root.Destroy();
			previewParts.RemoveAt( index );
		}
		previewParts.Insert( index, new( GameObject, kind ) );
	}

	void ShowBounds( BBox bounds, float strength )
	{
		boundsBlock ??= new( GameObject, PieceKind.Block );
		var root = boundsBlock.Root;
		root.Enabled = true;
		root.WorldPosition = ((bounds.Mins + bounds.Maxs) / 2).WithZ( bounds.Mins.z );
		root.WorldScale = Vector3.Max( bounds.Maxs - bounds.Mins, Vector3.One ) / PieceInfo.Of( PieceKind.Block ).Size;
		boundsBlock.TintAsPreview( colour, BoundsBodyAlpha * strength, OutlineAlpha * strength );
	}

	void UpdateHeldOutlines( int[] heldIds )
	{
		foreach ( var (id, outline) in heldOutlines.ToArray() )
		{
			if ( outline.IsValid() && heldIds.Contains( id ) ) continue;
			if ( outline.IsValid() ) outline.GameObject.Destroy();
			heldOutlines.Remove( id );
		}
		var courseView = CourseView.Current;
		if ( !courseView.IsValid() ) return;
		foreach ( int id in heldIds )
		{
			if ( heldOutlines.ContainsKey( id ) || courseView.ObjectOf( id ) is not { } partObject || session.Course.Find( id ) is not Piece piece ) continue;
			var outline = PieceArt.Outline( partObject, piece.Kind, false );
			outline.Tint = colour;
			outline.GameObject.LocalScale = Vector3.One * HeldOutlineScale;
			heldOutlines[id] = outline;
		}
	}

	void DestroyHeldOutlines()
	{
		foreach ( var outline in heldOutlines.Values )
			if ( outline.IsValid() ) outline.GameObject.Destroy();
		heldOutlines.Clear();
	}

	void UpdateBrush( BrushRing? brush )
	{
		if ( brush is not BrushRing ring || presence <= 0 )
		{
			brushRing?.Hide();
			return;
		}
		brushRing ??= new( GameObject, "Brush" );
		for ( int i = 0; i <= BrushSides; i++ )
		{
			float angle = i * MathF.Tau / BrushSides;
			var point = ring.Centre + new Vector3( MathF.Cos( angle ), MathF.Sin( angle ), 0 ) * ring.Radius;
			brushCircle[i] = point.WithZ( session.Course.Ground.HeightAt( point ) + BrushHeightAboveGround );
		}
		brushRing.Draw( brushCircle, colour.WithAlpha( BrushAlpha * presence ), StrokeWidthAt( ring.Centre ) );
	}

	void FlashAddedParts( Change change )
	{
		if ( !Source.IsValid() || !Source.Rider.IsValid() || change.Author != Source.Rider.Slot ) return;
		foreach ( var piece in change.Added.Take( PresenceState.MaxParts ) )
		{
			if ( flashes.Count >= MaxFlashes ) return;
			var part = new GlassPart( GameObject, piece.Kind );
			part.Root.WorldPosition = piece.Position;
			part.Root.WorldRotation = piece.Rotation;
			part.Root.WorldScale = Vector3.One * FlashScale;
			flashes.Add( (part, FlashSeconds) );
		}
	}

	void UpdateFlashes()
	{
		for ( int i = flashes.Count - 1; i >= 0; i-- )
		{
			var (part, secondsLeft) = flashes[i];
			secondsLeft -= Time.Delta;
			if ( secondsLeft <= 0 )
			{
				part.Root.Destroy();
				flashes.RemoveAt( i );
				continue;
			}
			float strength = secondsLeft / FlashSeconds;
			part.TintAsFlash( colour, FlashBodyAlpha * strength * strength, strength );
			flashes[i] = (part, secondsLeft);
		}
	}
}
