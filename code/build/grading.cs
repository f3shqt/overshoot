namespace Overshoot;

public enum GroundTool { Raise, Lower, Flatten, Restore }

/// <summary>The ground brushes. Each call is one dab, worked out from the course as it stands.</summary>
public static class Grading
{
	public const float MinRadius = 100, MaxRadius = 600, Beat = .15f;
	const float Speed = 14;

	public static float Falloff( float distance, float radius )
	{
		float t = Math.Clamp( 1 - distance / radius, 0, 1 );
		return t * t * (3 - 2 * t);
	}

	public static GroundEdit[] Brush( Course course, GroundTool tool, Vector3 centre, float radius, float level, IReadOnlyList<BBox> bodies = null )
	{
		var g = course.Ground;
		var edits = new List<GroundEdit>();
		radius = Math.Clamp( radius, MinRadius, MaxRadius );
		int Cell( float v ) => (int)MathF.Round( (v + g.Extent) / Ground.Cell );
		int reach = (int)MathF.Ceiling( radius / Ground.Cell );
		// The smallest brush must always hold the nearest vertex.
		int cx = Cell( centre.x ), cy = Cell( centre.y );
		for ( int y = cy - reach; y <= cy + reach; y++ )
			for ( int x = cx - reach; x <= cx + reach; x++ )
			{
				if ( !g.Inside( x, y ) || !g.Solid( x, y ) && !g.Solid( x - 1, y ) && !g.Solid( x, y - 1 ) && !g.Solid( x - 1, y - 1 ) ) continue;
				float dx = g.X( x ) - centre.x, dy = g.X( y ) - centre.y;
				float weight = Falloff( MathF.Sqrt( dx * dx + dy * dy ), radius );
				if ( x == cx && y == cy ) weight = MathF.Max( weight, .5f );
				if ( weight < .02f ) continue;
				int index = g.Index( x, y );
				short before = g.Edit( index );
				float now = g.Height( x, y ), rest = g.Base( x, y ), next = now;
				switch ( tool )
				{
					case GroundTool.Raise: next = now + Speed * weight; break;
					case GroundTool.Lower: next = now - Speed * weight; break;
					case GroundTool.Flatten: next = Towards( now, level, weight ); break;
					case GroundTool.Restore: next = Towards( now, rest, weight ); break;
				}
				if ( next == now ) continue;
				if ( next > now && bodies != null && Stood( bodies, g.X( x ), g.X( y ), now ) ) continue;
				var (low, high) = course.VertexRange( x, y );
				// Ground that touches a floating build is locked from then on, so stop just short of it.
				if ( high < Ground.MaxHeight ) high = MathF.Max( now, high - 2 );
				if ( high - low < Ground.Step ) continue;
				// Round inwards, so the host never finds a vertex a hair outside its range.
				int steps = (int)MathF.Round( (next - rest) / Ground.Step );
				int least = (int)MathF.Ceiling( (low - rest) / Ground.Step - .001f ), most = (int)MathF.Floor( (high - rest) / Ground.Step + .001f );
				if ( least > most ) continue;
				short after = (short)Math.Clamp( Math.Clamp( steps, least, most ), short.MinValue, short.MaxValue );
				if ( after != before ) edits.Add( new( index, before, after ) );
			}
		return edits.ToArray();
	}

	static float Towards( float now, float goal, float weight )
	{
		float gap = goal - now, move = gap * MathF.Min( 1, weight * .6f );
		// Finish the job instead of creeping up on it.
		if ( MathF.Abs( move ) < 2 ) move = Math.Clamp( gap, -2, 2 );
		return now + move;
	}

	/// <summary>Never lift the ground through someone standing on it.</summary>
	static bool Stood( IReadOnlyList<BBox> bodies, float x, float y, float height )
	{
		foreach ( var b in bodies )
			if ( b.Mins.x < x + Ground.Cell && b.Maxs.x > x - Ground.Cell && b.Mins.y < y + Ground.Cell && b.Maxs.y > y - Ground.Cell && b.Maxs.z > height && b.Mins.z < height + 60 ) return true;
		return false;
	}

	/// <summary>Cleared rocks inside the brush that can come back without landing in a build or on somebody.</summary>
	public static int[] Rocks( Course course, Vector3 centre, float radius, IReadOnlyList<BBox> bodies = null )
	{
		var rocks = new List<int>();
		foreach ( int i in course.HiddenScenery )
		{
			if ( (uint)i >= course.Preset.Scenery.Count || rocks.Count >= 64 ) continue;
			var rock = course.Preset.Scenery[i];
			if ( (rock.Position - centre).WithZ( 0 ).Length > radius ) continue;
			var room = BBox.FromPositionAndSize( rock.Position + Vector3.Up * 40, 90 * MathF.Max( 1, rock.Scale ) );
			if ( course.Near( room ).Any() || bodies?.Any( b => Solids.Touch( b, room ) ) == true ) continue;
			rocks.Add( i );
		}
		return rocks.ToArray();
	}

	/// <summary>Join the dabs of one stroke for undo. Null when they are too large together.</summary>
	public static Change Merge( Change first, Change second )
	{
		var ground = first.Terrain.ToDictionary( t => t.Vertex );
		foreach ( var t in second.Terrain ) ground[t.Vertex] = ground.TryGetValue( t.Vertex, out var old ) ? old with { After = t.After } : t;
		var terrain = ground.Values.Where( t => t.Before != t.After ).ToArray();
		var shown = first.Shown.Union( second.Shown ).ToArray();
		if ( terrain.Length > Change.MaxTerrain || shown.Length > Change.MaxScenery ) return null;
		return new Change { Terrain = terrain, Shown = shown, Author = second.Author };
	}
}
