namespace Overshoot;

/// <summary>Collects a world's starter parts with request IDs, and lays pads flush on the ground.</summary>
internal sealed class Parts
{
	public readonly List<Piece> List = new();
	readonly Ground ground;
	public Parts( Ground ground ) => this.ground = ground;

	public int Add( PieceKind kind, Vector3 at, float yaw = 0, int mount = 0 ) => Add( kind, at, Rotation.FromYaw( yaw ), mount );

	public int Add( PieceKind kind, Vector3 at, Rotation turn, int mount = 0 )
	{
		int id = -1 - List.Count;
		List.Add( new Piece( id, kind, at, turn, mount ) );
		return id;
	}

	/// <summary>Ground pose under a footprint: the average plane, lifted so that no corner sinks out of sight.</summary>
	public static (Vector3 Point, Rotation Turn) Rest( Ground ground, float x, float y, float yaw, float halfX, float halfY )
	{
		var turn = Rotation.FromYaw( yaw );
		Vector3 f = turn.Forward, l = turn.Left, at = new( x, y, 0 );
		float H( float u, float v ) => ground.HeightAt( at + f * (u * halfX) + l * (v * halfY) );
		float a = H( 1, 1 ), b = H( 1, -1 ), c = H( -1, 1 ), d = H( -1, -1 ), mid = H( 0, 0 );
		float rise = (a + b - c - d) / 4, tilt = (a + c - b - d) / 4;
		var ahead = (f * halfX + Vector3.Up * rise).Normal;
		var side = (l * halfY + Vector3.Up * tilt).Normal;
		var up = Vector3.Cross( ahead, side ).Normal;
		float level = (a + b + c + d) / 4;
		return (at.WithZ( level + MathF.Max( 0, mid - level ) ), Rotation.LookAt( ahead, up ));
	}

	public int Lay( PieceKind kind, float x, float y, float yaw )
	{
		var size = PieceInfo.Of( kind ).Size;
		var (point, turn) = Rest( ground, x, y, yaw, size.x / 2, size.y / 2 );
		return Add( kind, point, turn );
	}

	/// <summary>Strips one after another along the arrow, centred on the line.</summary>
	public void Strips( float x, float y, float yaw, int count )
	{
		var step = Rotation.FromYaw( yaw ).Forward * 100;
		for ( int i = 0; i < count; i++ ) Lay( PieceKind.BoostStrip, x + step.x * i, y + step.y * i, yaw );
	}

	/// <summary>A column of blocks from the base up to a height that is a multiple of 25.</summary>
	public void Column( float x, float y, float low, float high )
	{
		while ( high - low >= 49 ) { Add( PieceKind.Block, new( x, y, low ) ); low += 50; }
		if ( high - low >= 24 ) Add( PieceKind.HalfBlock, new( x, y, low ) );
	}

	/// <summary>A platform of 200 inch decks on corner columns. X and Y are its lowest corner, top is the riding surface.</summary>
	public int[] Platform( float x, float y, int along, int across, float low, float top )
	{
		var decks = new int[along * across];
		for ( int j = 0; j < across; j++ )
			for ( int i = 0; i < along; i++ )
				decks[j * along + i] = Add( PieceKind.Deck, new( x + 100 + i * 200, y + 100 + j * 200, top - 25 ) );
		for ( int j = 0; j <= across; j++ )
			for ( int i = 0; i <= along; i++ )
				Column( x + (i == 0 ? 25 : i == along ? along * 200 - 25 : i * 200), y + (j == 0 ? 25 : j == across ? across * 200 - 25 : j * 200), low, top - 25 );
		return decks;
	}
}

/// <summary>Places trees, rocks and props from a seed, clear of roads, routes and starter parts.</summary>
internal sealed class Planter
{
	public readonly List<SceneryItem> List = new();
	readonly List<(float X, float Y, float R)> taken = new();
	readonly List<BBox> built;
	readonly WorldLook look;
	readonly Ground ground;
	readonly Vector3[][] routes;
	readonly Func<float, float, bool> open;
	public Dice Dice;

	/// <summary>Open marks ground that has to stay empty for building.</summary>
	public Planter( WorldLook look, Ground ground, int seed, Func<float, float, bool> open = null )
	{
		this.look = look;
		this.ground = ground;
		this.open = open;
		Dice = new Dice( seed );
		built = look.Preset.Starter( ground ).Select( Solids.Bounds ).ToList();
		routes = look.Routes( ground ).Select( r => r.Points ).ToArray();
	}

	public static float Radius( string model ) => model switch
	{
		"tall_pine" => 62, "shore_pine" => 47, "slate_outcrop" => 68, "slate_stones" => 41, "flower_shrub" => 30,
		"gold_grass" => 18, "harbor_beacon" => 95, "work_lamp" => 20, "bell_buoy" => 30, "coastal_freighter" => 440, _ => 40
	};
	public static bool Tree( string model ) => model is "tall_pine" or "shore_pine";
	public static bool Rock( string model ) => model is "slate_outcrop" or "slate_stones";
	public static bool Floats( string model ) => model is "bell_buoy" or "coastal_freighter";

	public bool Clear( float x, float y, float radius, float lane )
	{
		if ( !ground.Solid( new Vector3( x, y, 0 ) ) ) return false;
		if ( look.Preset.Land != null )
			for ( int i = 0; i < 8; i++ )
				if ( !ground.Solid( new Vector3( x + MathF.Cos( i * MathF.PI / 4 ) * (radius + 40), y + MathF.Sin( i * MathF.PI / 4 ) * (radius + 40), 0 ) ) ) return false;
		foreach ( var t in taken )
			if ( Shape.Length( t.X - x, t.Y - y ) < t.R + radius ) return false;
		foreach ( var b in built )
			if ( x > b.Mins.x - radius - 60 && x < b.Maxs.x + radius + 60 && y > b.Mins.y - radius - 60 && y < b.Maxs.y + radius + 60 ) return false;
		if ( Shape.Length( x - look.Preset.Spawn.x, y - look.Preset.Spawn.y ) < 420 + radius ) return false;
		foreach ( var r in routes )
			for ( int i = 1; i < r.Length; i++ )
				if ( Beside( r[i - 1], r[i], x, y ) < lane + radius ) return false;
		return true;
	}

	internal static float Beside( Vector3 a, Vector3 b, float x, float y )
	{
		float dx = b.x - a.x, dy = b.y - a.y, t = Math.Clamp( ((x - a.x) * dx + (y - a.y) * dy) / MathF.Max( 1, dx * dx + dy * dy ), 0, 1 );
		return Shape.Length( a.x + dx * t - x, a.y + dy * t - y );
	}

	/// <summary>False when the spot is not free. Roots sink so nothing hangs over a slope.</summary>
	public bool Plant( string model, float x, float y, float scale = 1, float? yaw = null, float lane = 230, bool force = false )
	{
		float turn = yaw ?? Dice.Range( 0, 360 ), radius = Radius( model ) * scale;
		if ( !force )
		{
			if ( open?.Invoke( x, y ) == true || !Clear( x, y, radius, lane ) ) return false;
			var at = new Vector3( x, y, ground.HeightAt( x, y ) );
			if ( look.Preset.Water is float sea && at.z < sea + 22 ) return false;
			if ( look.Coats.Any( c => c.Inside( at ) < radius * .5f ) && !Rock( model ) && model != "gold_grass" ) return false;
			ground.Sample( x, y, out var normal );
			if ( normal.z < (Rock( model ) ? .72f : .8f) ) return false;
		}
		float z = ground.HeightAt( x, y ), foot = Radius( model ) * scale * (Tree( model ) ? .25f : .75f);
		for ( int i = 0; i < 8; i++ ) z = MathF.Min( z, ground.HeightAt( x + MathF.Cos( i * MathF.PI / 4 ) * foot, y + MathF.Sin( i * MathF.PI / 4 ) * foot ) );
		// A deep sink would leave only a treetop. Leave that spot empty instead.
		if ( !force && ground.HeightAt( x, y ) - z > 60 * scale ) return false;
		taken.Add( (x, y, radius) );
		List.Add( new SceneryItem( model, new Vector3( x, y, z - (Tree( model ) ? 4 : Rock( model ) ? 5 : 0) ), turn, scale, Tree( model ) || Rock( model ) ) );
		return true;
	}

	/// <summary>Something afloat, outside the ground rules.</summary>
	public void Float( string model, float x, float y, float yaw ) =>
		List.Add( new SceneryItem( model, new Vector3( x, y, look.Preset.Water.Value - (model == "bell_buoy" ? 6 : 8) ), yaw, 1, false ) );

	/// <summary>A stand of trees or a rock group with a little undergrowth.</summary>
	public void Stand( float x, float y, float spread, int big, bool rocks, int small = 3, float lane = 230 )
	{
		for ( int i = 0; i < big + small; i++ )
		{
			float angle = Dice.Range( 0, MathF.Tau ), far = MathF.Sqrt( Dice.Unit() ) * spread;
			string model = i < big ? rocks ? Dice.Pick( 3 ) == 0 ? "slate_stones" : "slate_outcrop" : Dice.Pick( 5 ) < 3 ? "tall_pine" : "shore_pine"
				: Dice.Pick( 4 ) switch { 0 => "slate_stones", 1 => "flower_shrub", _ => "gold_grass" };
			Plant( model, x + MathF.Cos( angle ) * far, y + MathF.Sin( angle ) * far, Dice.Range( i < big ? .9f : .85f, i < big ? 1.55f : 1.3f ), null, lane );
		}
	}
}
