namespace Overshoot;

internal sealed class Planter
{
	const float DefaultRouteClearance = 230, SpawnClearance = 420, PieceClearance = 60, RimClearance = 40;
	const float MinHeightAboveSea = 22;
	const float MaxSink = 60;
	const int PointsAround = 8;

	readonly WorldLook look;
	readonly Ground ground;
	readonly Func<float, float, bool> isReservedForBuilding;
	readonly BBox[] pieceBounds;
	readonly Vector3[][] routes;
	readonly List<(float X, float Y, float Radius)> occupied = new();
	readonly List<SceneryItem> items = new();

	public Planter( WorldLook look, Ground ground, int seed, Func<float, float, bool> isReservedForBuilding )
	{
		this.look = look;
		this.ground = ground;
		this.isReservedForBuilding = isReservedForBuilding;
		Dice = new Dice( seed );
		pieceBounds = look.Preset.StarterPieces( ground ).Select( Solids.Bounds ).ToArray();
		routes = look.Routes( ground ).Select( route => route.FeetPositions ).ToArray();
	}

	public Dice Dice { get; }
	public IReadOnlyList<SceneryItem> Items => items;

	public void Plant( string model, float x, float y, float yaw ) => Add( model, x, y, yaw, 1, LowestGroundUnder( model, x, y, 1 ) );

	public void PlantIfClear( string model, float x, float y, float yaw, float scale = 1, float routeClearance = DefaultRouteClearance )
	{
		float radius = SceneryModel.RadiusOf( model ) * scale;
		if ( isReservedForBuilding( x, y ) || !IsClear( x, y, radius, routeClearance ) || !CanGrowOn( model, x, y, radius ) ) return;
		float lowest = LowestGroundUnder( model, x, y, scale );
		bool wouldLeaveOnlyTheTop = ground.HeightAt( x, y ) - lowest > MaxSink * scale;
		if ( !wouldLeaveOnlyTheTop ) Add( model, x, y, yaw, scale, lowest );
	}

	public void PlantCluster( float x, float y, float spread, int bigCount, bool isRocky, int smallCount = 3, float routeClearance = DefaultRouteClearance )
	{
		for ( int i = 0; i < bigCount + smallCount; i++ )
		{
			bool isBig = i < bigCount;
			float angle = Dice.Radians(), distance = MathF.Sqrt( Dice.ZeroToOne() ) * spread;
			string model = isBig ? PickBigModel( isRocky ) : PickSmallModel();
			float scale = isBig ? Dice.Range( .9f, 1.55f ) : Dice.Range( .85f, 1.3f );
			PlantIfClear( model, x + MathF.Cos( angle ) * distance, y + MathF.Sin( angle ) * distance, Dice.Yaw(), scale, routeClearance );
		}
	}

	public void Float( string model, float x, float y, float yaw )
	{
		float draught = model == SceneryModel.BellBuoy ? 6 : 8;
		items.Add( new SceneryItem( model, new Vector3( x, y, look.Preset.Water.Value - draught ), yaw, 1, false ) );
	}

	string PickBigModel( bool isRocky )
	{
		if ( isRocky ) return Dice.OneIn( 3 ) ? SceneryModel.SlateStones : SceneryModel.SlateOutcrop;
		return Dice.Pick( 5 ) < 3 ? SceneryModel.TallPine : SceneryModel.ShorePine;
	}

	string PickSmallModel() => Dice.Pick( 4 ) switch
	{
		0 => SceneryModel.SlateStones,
		1 => SceneryModel.FlowerShrub,
		_ => SceneryModel.GoldGrass
	};

	void Add( string model, float x, float y, float yaw, float scale, float groundHeight )
	{
		bool isTree = SceneryModel.IsTree( model ), isRock = SceneryModel.IsRock( model );
		float embedding = isTree ? 4 : isRock ? 5 : 0;
		occupied.Add( (x, y, SceneryModel.RadiusOf( model ) * scale) );
		items.Add( new SceneryItem( model, new Vector3( x, y, groundHeight - embedding ), yaw, scale, isTree || isRock ) );
	}

	bool IsClear( float x, float y, float radius, float routeClearance ) =>
		IsClearOfRims( x, y, radius )
		&& !occupied.Any( other => Shape.Length( other.X - x, other.Y - y ) < other.Radius + radius )
		&& !pieceBounds.Any( bounds => IsNearPiece( bounds, x, y, radius ) )
		&& Shape.Length( x - look.Preset.Spawn.x, y - look.Preset.Spawn.y ) >= SpawnClearance + radius
		&& !routes.Any( route => IsNearRoute( route, x, y, routeClearance + radius ) );

	bool IsClearOfRims( float x, float y, float radius )
	{
		if ( !ground.IsSolid( new Vector3( x, y, 0 ) ) ) return false;
		return look.Preset.Land == null || CircleAround( x, y, radius + RimClearance ).All( point => ground.IsSolid( new Vector3( point.X, point.Y, 0 ) ) );
	}

	static bool IsNearPiece( BBox bounds, float x, float y, float radius ) =>
		x > bounds.Mins.x - radius - PieceClearance && x < bounds.Maxs.x + radius + PieceClearance
		&& y > bounds.Mins.y - radius - PieceClearance && y < bounds.Maxs.y + radius + PieceClearance;

	static bool IsNearRoute( Vector3[] route, float x, float y, float distance )
	{
		for ( int i = 1; i < route.Length; i++ )
			if ( DistanceToSegment( route[i - 1], route[i], x, y ) < distance ) return true;
		return false;
	}

	static float DistanceToSegment( Vector3 from, Vector3 to, float x, float y )
	{
		float stepX = to.x - from.x, stepY = to.y - from.y;
		float share = Math.Clamp( ((x - from.x) * stepX + (y - from.y) * stepY) / MathF.Max( 1, stepX * stepX + stepY * stepY ), 0, 1 );
		return Shape.Length( from.x + stepX * share - x, from.y + stepY * share - y );
	}

	bool CanGrowOn( string model, float x, float y, float radius )
	{
		bool isRock = SceneryModel.IsRock( model );
		var position = new Vector3( x, y, ground.Sample( x, y, out var normal ) );
		if ( look.Preset.Water is float seaLevel && position.z < seaLevel + MinHeightAboveSea ) return false;
		bool growsOnCoats = isRock || model == SceneryModel.GoldGrass;
		if ( !growsOnCoats && look.CoatsFromTopDown.Any( coat => coat.SignedDistance( position ) < radius * .5f ) ) return false;
		return normal.z >= (isRock ? .72f : .8f);
	}

	float LowestGroundUnder( string model, float x, float y, float scale )
	{
		float rootRadius = SceneryModel.RadiusOf( model ) * scale * (SceneryModel.IsTree( model ) ? .25f : .75f);
		return CircleAround( x, y, rootRadius ).Aggregate( ground.HeightAt( x, y ), ( lowest, point ) => MathF.Min( lowest, ground.HeightAt( point.X, point.Y ) ) );
	}

	static IEnumerable<(float X, float Y)> CircleAround( float x, float y, float radius )
	{
		for ( int i = 0; i < PointsAround; i++ )
			yield return (x + MathF.Cos( i * MathF.PI / 4 ) * radius, y + MathF.Sin( i * MathF.PI / 4 ) * radius);
	}
}
