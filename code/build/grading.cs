namespace Overshoot;

public enum GroundTool { Raise, Lower, Flatten, Restore }

public static class Grading
{
	public const float MinRadius = 100, MaxRadius = 600, SecondsBetweenDabs = .15f;

	const float HeightPerDab = 14, LevelledSharePerDab = .6f, MinLevelledPerDab = 2;
	const float MinWeight = .02f, MinCentreWeight = .5f;
	const float ClearanceUnderBuild = 2;
	const float StepRoundingSlack = .001f;
	const float BodyClearance = 60;
	const int MaxRocksPerDab = 64;
	const float RockCentreHeight = 40, RockRoom = 90;

	public static GroundEdit[] Dab( Course course, GroundTool tool, Vector3 centre, float radius, float level, IReadOnlyList<BBox> bodies )
	{
		var ground = course.Ground;
		var edits = new List<GroundEdit>();
		radius = Math.Clamp( radius, MinRadius, MaxRadius );
		int NearestVertex( float position ) => (int)MathF.Round( (position + ground.Extent) / Ground.Cell );
		int reach = (int)MathF.Ceiling( radius / Ground.Cell );
		int centreX = NearestVertex( centre.x ), centreY = NearestVertex( centre.y );
		for ( int y = centreY - reach; y <= centreY + reach; y++ )
			for ( int x = centreX - reach; x <= centreX + reach; x++ )
			{
				if ( !ground.HasVertex( x, y ) || !TouchesSolidCell( ground, x, y ) ) continue;
				float weight = Weight( ground.PositionOf( x ) - centre.x, ground.PositionOf( y ) - centre.y, radius );
				if ( x == centreX && y == centreY ) weight = MathF.Max( weight, MinCentreWeight );
				if ( weight < MinWeight ) continue;
				float height = ground.Height( x, y );
				float wanted = WantedHeight( tool, height, level, ground.BaseHeight( x, y ), weight );
				if ( wanted == height || wanted > height && WouldLiftSomeone( bodies, ground.PositionOf( x ), ground.PositionOf( y ), height ) ) continue;
				int vertex = ground.Index( x, y );
				short before = ground.EditSteps( vertex );
				if ( AllowedSteps( course, x, y, wanted ) is short after && after != before ) edits.Add( new( vertex, before, after ) );
			}
		return edits.ToArray();
	}

	public static int[] RestorableRocks( Course course, Vector3 centre, float radius, IReadOnlyList<BBox> bodies )
	{
		bool CanComeBack( int index )
		{
			if ( (uint)index >= course.Preset.Scenery.Count ) return false;
			var rock = course.Preset.Scenery[index];
			if ( (rock.Position - centre).WithZ( 0 ).Length > radius ) return false;
			var room = BBox.FromPositionAndSize( rock.Position + Vector3.Up * RockCentreHeight, RockRoom * MathF.Max( 1, rock.Scale ) );
			return !course.Near( room ).Any() && !bodies.Any( body => Solids.Touch( body, room ) );
		}
		return course.HiddenScenery.Where( CanComeBack ).Take( MaxRocksPerDab ).ToArray();
	}

	/// <summary>Joins the dabs of one stroke for undo. Null when they are too large together.</summary>
	public static Change Merge( Change first, Change second )
	{
		var editsByVertex = first.Terrain.ToDictionary( edit => edit.Vertex );
		foreach ( var edit in second.Terrain )
			editsByVertex[edit.Vertex] = editsByVertex.TryGetValue( edit.Vertex, out var earlier ) ? earlier with { StepsAfter = edit.StepsAfter } : edit;
		var terrain = editsByVertex.Values.Where( edit => edit.StepsBefore != edit.StepsAfter ).ToArray();
		var shown = first.ShownScenery.Union( second.ShownScenery ).ToArray();
		if ( terrain.Length > Change.MaxTerrain || shown.Length > Change.MaxScenery ) return null;
		return new Change { Terrain = terrain, ShownScenery = shown, Author = second.Author };
	}

	static bool TouchesSolidCell( Ground ground, int x, int y ) =>
		ground.IsSolid( x, y ) || ground.IsSolid( x - 1, y ) || ground.IsSolid( x, y - 1 ) || ground.IsSolid( x - 1, y - 1 );

	static float Weight( float x, float y, float radius ) => Easing.SmoothStep( 1 - MathF.Sqrt( x * x + y * y ) / radius );

	static float WantedHeight( GroundTool tool, float height, float level, float naturalHeight, float weight ) => tool switch
	{
		GroundTool.Raise => height + HeightPerDab * weight,
		GroundTool.Lower => height - HeightPerDab * weight,
		GroundTool.Flatten => MoveTowards( height, level, weight ),
		GroundTool.Restore => MoveTowards( height, naturalHeight, weight ),
		_ => height
	};

	static float MoveTowards( float height, float goal, float weight )
	{
		float gap = goal - height, move = gap * MathF.Min( 1, weight * LevelledSharePerDab );
		bool creeping = MathF.Abs( move ) < MinLevelledPerDab;
		return height + (creeping ? Math.Clamp( gap, -MinLevelledPerDab, MinLevelledPerDab ) : move);
	}

	static short? AllowedSteps( Course course, int x, int y, float wanted )
	{
		var ground = course.Ground;
		float height = ground.Height( x, y ), naturalHeight = ground.BaseHeight( x, y );
		var (low, high) = course.VertexRange( x, y );
		// Ground that touches a floating build is locked from then on, so stop just short of it.
		if ( high < Ground.MaxHeight ) high = MathF.Max( height, high - ClearanceUnderBuild );
		if ( high - low < Ground.Step ) return null;
		int steps = (int)MathF.Round( (wanted - naturalHeight) / Ground.Step );
		// Round inwards, so the host never finds a vertex a hair outside its range.
		int least = (int)MathF.Ceiling( (low - naturalHeight) / Ground.Step - StepRoundingSlack );
		int most = (int)MathF.Floor( (high - naturalHeight) / Ground.Step + StepRoundingSlack );
		if ( least > most ) return null;
		return (short)Math.Clamp( Math.Clamp( steps, least, most ), short.MinValue, short.MaxValue );
	}

	static bool WouldLiftSomeone( IReadOnlyList<BBox> bodies, float x, float y, float height ) => bodies.Any( body =>
		body.Mins.x < x + Ground.Cell && body.Maxs.x > x - Ground.Cell &&
		body.Mins.y < y + Ground.Cell && body.Maxs.y > y - Ground.Cell &&
		body.Maxs.z > height && body.Mins.z < height + BodyClearance );
}
