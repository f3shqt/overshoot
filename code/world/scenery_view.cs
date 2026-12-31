namespace Overshoot;

public sealed class SceneryTag : Component { public int Index { get; set; } }

internal sealed class SceneryView
{
	const int MaxLitLamps = 12;
	const float ReseatTolerance = .01f;

	readonly record struct GroundedProp( GameObject Prop, int Index, float HeightAboveGround );
	readonly record struct FloatingProp( GameObject Prop, SceneryItem Item );

	readonly Course course;
	readonly GameObject grove;
	readonly List<GroundedProp> grounded = new();
	readonly List<FloatingProp> floating = new();
	int litLamps;

	public SceneryView( GameObject world, Course course )
	{
		this.course = course;
		grove = Kit.Child( world, "Scenery", Vector3.Zero, Rotation.Identity );
		var items = course.Preset.Scenery;
		for ( int i = 0; i < items.Count; i++ )
			if ( SceneryModel.IsAfloat( items[i].Model ) ) floating.Add( new( Place( i, items[i], items[i].Position ), items[i] ) );
			else PlaceOnGround( i, items[i] );
		HideCleared();
	}

	GameObject Place( int index, SceneryItem item, Vector3 position )
	{
		var prop = Kit.Place( grove, item.Model, position, Rotation.FromYaw( item.Yaw ) );
		prop.LocalScale = Vector3.One * item.Scale;
		prop.AddComponent<SceneryTag>().Index = index;
		prop.Tags.Add( "scenery" );
		return prop;
	}

	void PlaceOnGround( int index, SceneryItem item )
	{
		float heightAboveGround = item.Position.z - PresetHeightAt( course.Ground, item.Position );
		var prop = Place( index, item, item.Position.WithZ( course.Ground.HeightAt( item.Position ) + heightAboveGround ) );
		AddContactsAndLights( prop, item.Model );
		grounded.Add( new( prop, index, heightAboveGround ) );
	}

	void AddContactsAndLights( GameObject prop, string model )
	{
		void Contact( Vector3 size, float centreHeight ) => Kit.Contact( prop, "Contact", Vector3.Up * centreHeight, size );
		switch ( model )
		{
			case SceneryModel.TallPine: Contact( new( 18, 18, 124 ), 58 ); break;
			case SceneryModel.ShorePine: Contact( new( 16, 16, 104 ), 48 ); break;
			case SceneryModel.SlateOutcrop: Contact( new( 99, 76, 92 ), 42 ); break;
			case SceneryModel.SlateStones: Contact( new( 64, 44, 28 ), 12 ); break;
			case SceneryModel.WorkLamp:
				Contact( new( 9, 9, 80 ), 40 );
				if ( litLamps++ < MaxLitLamps ) Kit.Glow( prop, new Vector3( 18, 0, 70 ), new Color( 1, .62f, .26f ) * 2.2f, 190 );
				break;
			case SceneryModel.HarborBeacon:
				Contact( new( 140, 140, 24 ), 8 );
				Contact( new( 97, 97, 350 ), 175 );
				Kit.Glow( prop, Vector3.Up * 354, new Color( 1, .58f, .22f ) * 5, 420 );
				break;
		}
	}

	static float PresetHeightAt( Ground ground, Vector3 position )
	{
		float shareX = Math.Clamp( (position.x + ground.Extent) / Ground.Cell, 0, ground.Cells - .001f ), shareY = Math.Clamp( (position.y + ground.Extent) / Ground.Cell, 0, ground.Cells - .001f );
		int x = (int)shareX, y = (int)shareY;
		shareX -= x;
		shareY -= y;
		float southWest = ground.BaseHeight( x, y ), southEast = ground.BaseHeight( x + 1, y ), northEast = ground.BaseHeight( x + 1, y + 1 ), northWest = ground.BaseHeight( x, y + 1 );
		bool isSouthEastHalf = shareX >= shareY;
		float slopeX = isSouthEastHalf ? southEast - southWest : northEast - northWest;
		float slopeY = isSouthEastHalf ? northEast - southEast : northWest - southWest;
		return southWest + slopeX * shareX + slopeY * shareY;
	}

	public void HideCleared()
	{
		foreach ( var (prop, index, _) in grounded )
		{
			if ( !prop.IsValid() ) continue;
			bool isShown = !course.HiddenScenery.Contains( index );
			if ( prop.Enabled != isShown ) prop.Enabled = isShown;
		}
	}

	public void FollowGround()
	{
		foreach ( var (prop, _, heightAboveGround) in grounded )
		{
			if ( !prop.IsValid() ) continue;
			var position = prop.LocalPosition;
			float height = course.Ground.HeightAt( position ) + heightAboveGround;
			if ( MathF.Abs( height - position.z ) > ReseatTolerance ) prop.LocalPosition = position.WithZ( height );
		}
	}

	public void Rock( float time )
	{
		for ( int i = 0; i < floating.Count; i++ )
		{
			var (prop, item) = floating[i];
			if ( !prop.IsValid() ) continue;
			bool isShip = item.Model == SceneryModel.CoastalFreighter;
			float phase = time * (isShip ? .5f : 1.4f) + i * 1.76f, maxTilt = isShip ? .5f : 4;
			var tilt = Rotation.From( maxTilt * MathF.Sin( phase ), 0, maxTilt * .7f * MathF.Cos( phase * 1.4f ) );
			prop.LocalPosition = prop.LocalPosition.WithZ( item.Position.z + 2 * MathF.Cos( phase ) );
			prop.LocalRotation = Rotation.FromYaw( item.Yaw ) * tilt;
		}
	}
}
