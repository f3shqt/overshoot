namespace Overshoot;

/// <summary>Moving, turning and copying sets of finished parts. Always worked out from the untouched originals,
/// so a set can be turned and stamped all day without drifting.</summary>
public static class Editing
{
	public const int Limit = 256;

	public static BBox Bounds( IReadOnlyList<Piece> parts )
	{
		var box = Solids.Bounds( parts[0] );
		foreach ( var p in parts )
		{
			var b = Solids.Bounds( p );
			box = new BBox( Vector3.Min( box.Mins, b.Mins ), Vector3.Max( box.Maxs, b.Maxs ) );
		}
		return box;
	}

	/// <summary>Quarter turns about an upright axis through the pivot.</summary>
	public static Piece[] Turned( IReadOnlyList<Piece> parts, Vector3 pivot, int quarters )
	{
		quarters = Placing.Wrap( quarters );
		if ( quarters == 0 ) return parts.ToArray();
		return parts.Select( p =>
		{
			int q = Placing.QuarterOf( p.Rotation );
			var turn = q >= 0 ? Placing.Quarter( q + quarters ) : (Placing.Quarter( quarters ) * p.Rotation).Normal;
			return p with { Position = pivot + Placing.Turn( p.Position - pivot, quarters ), Rotation = turn };
		} ).ToArray();
	}

	public static Piece[] Shifted( IReadOnlyList<Piece> parts, Vector3 by ) => parts.Select( p => p with { Position = p.Position + by } ).ToArray();

	/// <summary>Carry the whole set along with one of its parts.</summary>
	public static Piece[] Follow( IReadOnlyList<Piece> parts, Piece root, Piece target )
	{
		int a = Placing.QuarterOf( root.Rotation ), b = Placing.QuarterOf( target.Rotation );
		if ( a >= 0 && b >= 0 )
			return Turned( parts, root.Position, b - a ).Select( p => p.Id == root.Id ? p with { Position = target.Position, Rotation = target.Rotation } : p with { Position = p.Position - root.Position + target.Position } ).ToArray();
		var turn = target.Rotation * root.Rotation.Inverse;
		return parts.Select( p => p.Id == root.Id ? p with { Position = target.Position, Rotation = target.Rotation }
			: p with { Position = target.Position + turn * (p.Position - root.Position), Rotation = (turn * p.Rotation).Normal } ).ToArray();
	}

	/// <summary>The one part everything else in the set is fixed to, or null for a loose set.</summary>
	public static Piece? Root( IReadOnlyList<Piece> parts )
	{
		var ids = parts.Select( p => p.Id ).ToHashSet();
		Piece? root = null;
		foreach ( var p in parts )
		{
			if ( p.Mount != 0 && ids.Contains( p.Mount ) ) continue;
			if ( root != null ) return null;
			root = p;
		}
		return root;
	}

	/// <summary>The hand that would put this part down exactly as it stands now.</summary>
	public static Hand Holding( Piece p )
	{
		var forward = p.Rotation.Forward;
		int facing = Placing.Nearest( forward );
		if ( p.Info.Structure ) return new( p.Kind, facing );
		if ( p.Info.Prop )
		{
			float yaw = MathF.Atan2( forward.y, forward.x ) * 180 / MathF.PI - (p.Kind == PieceKind.Boombox ? 180 : 0);
			return new( p.Kind, 0, 0, (int)MathF.Round( yaw / Placing.Degrees ) );
		}
		var up = p.Rotation.Up;
		var lead = Placing.Lead( up, facing );
		float angle = MathF.Atan2( Vector3.Dot( Vector3.Cross( lead, forward ), up ), Vector3.Dot( lead, forward ) ) * 180 / MathF.PI;
		return new( p.Kind, facing, 0, (int)MathF.Round( angle / Placing.Degrees ) );
	}

	/// <summary>Where a carried set lands. Parts keep their IDs here. Use <see cref="Stamp"/> for the change.</summary>
	public static Piece[] Place( Course course, IReadOnlyList<Piece> parts, Aim aim, Hand hand, bool copy, out string problem )
	{
		var skip = copy ? null : parts.Select( p => p.Id ).ToHashSet();
		problem = null;
		Piece[] result;
		if ( Root( parts ) is Piece root )
		{
			var spot = Placing.At( course, aim, hand with { Kind = root.Kind }, skip );
			problem = spot.Problem;
			result = Follow( parts, root, spot.Piece );
			if ( !root.Info.Structure )
				result = result.Select( p => p.Id == root.Id ? p with { Mount = spot.Piece.Mount } : p ).ToArray();
			return result;
		}

		var solid = parts.Where( p => p.Info.Structure ).ToArray();
		var box = Bounds( solid.Length > 0 ? solid : parts );
		var pivot = ((box.Mins + box.Maxs) / 2).WithZ( box.Mins.z );
		var size = box.Maxs - box.Mins;
		if ( hand.Quarters % 2 != 0 ) size = new( size.y, size.x, size.z );
		var at = aim.Point;
		if ( MathF.Abs( aim.Normal.z ) < .5f )
		{
			bool alongX = MathF.Abs( aim.Normal.x ) > MathF.Abs( aim.Normal.y );
			at += alongX ? new Vector3( MathF.Sign( aim.Normal.x ) * size.x / 2, 0, 0 ) : new Vector3( 0, MathF.Sign( aim.Normal.y ) * size.y / 2, 0 );
			float foot = aim.Piece != 0 ? course.BoundsOf( aim.Piece ).Mins.z : 0;
			at.z = foot + MathF.Floor( (at.z - foot + .01f) / Placing.Grid ) * Placing.Grid;
		}
		else if ( aim.Normal.z < 0 ) at.z -= size.z;
		// The set keeps its own place between grid lines, so its edges still meet everything else.
		float ox = box.Mins.x - MathF.Round( box.Mins.x / Placing.Grid ) * Placing.Grid, oy = box.Mins.y - MathF.Round( box.Mins.y / Placing.Grid ) * Placing.Grid;
		if ( hand.Quarters % 2 != 0 || MathF.Abs( ox ) < .01f && MathF.Abs( oy ) < .01f ) ox = oy = 0;
		at.x = Placing.Snap( at.x, size.x, ox );
		at.y = Placing.Snap( at.y, size.y, oy );
		var turned = Turned( parts, pivot, hand.Quarters );
		if ( aim.Piece == 0 && !aim.Air && solid.Length > 0 )
		{
			at.z = float.MinValue;
			var shift = (at - pivot).WithZ( 0 );
			foreach ( var p in turned )
			{
				if ( !p.Info.Structure || p.Position.z > box.Mins.z + 51 ) continue;
				float level = Placing.Level( course.Ground, p.Info, p.Position + shift, Math.Max( 0, Placing.QuarterOf( p.Rotation ) ) );
				at.z = MathF.Max( at.z, level - (p.Position.z - box.Mins.z) );
			}
		}
		result = Shifted( turned, at - pivot );

		// Plates that belong to something left behind need a new surface.
		var ids = parts.Select( p => p.Id ).ToHashSet();
		for ( int i = 0; i < result.Length; i++ )
		{
			var p = result[i];
			if ( p.Info.Structure || p.Mount != 0 && ids.Contains( p.Mount ) ) continue;
			int? mount = Placing.Support( course, p, q => copy || !ids.Contains( q.Id ) );
			if ( mount == null ) problem ??= "Nothing to fix it to";
			result[i] = p with { Mount = mount ?? 0 };
		}
		return result;
	}

	/// <summary>A move keeps every ID. A copy gets request numbers, and mounts inside the set follow them.</summary>
	public static Change Stamp( IReadOnlyList<Piece> originals, IReadOnlyList<Piece> placed, bool copy )
	{
		if ( !copy ) return new Change { Removed = originals.ToArray(), Added = placed.ToArray() };
		var map = new Dictionary<int, int>();
		for ( int i = 0; i < placed.Count; i++ ) map[placed[i].Id] = -1 - i;
		return new Change { Added = placed.Select( p => p with { Id = map[p.Id], Mount = map.TryGetValue( p.Mount, out int m ) ? m : p.Mount, Partner = map.GetValueOrDefault( p.Partner ) } ).ToArray() };
	}

	public static Change Remove( Course course, IEnumerable<int> ids ) => new() { Removed = course.WithMounted( ids ).ToArray() };

	/// <summary>Everything whose footprint touches a rectangle on the map, at any height.</summary>
	public static List<int> Range( Course course, Vector3 a, Vector3 b )
	{
		var low = Vector3.Min( a, b ).WithZ( -20000 );
		var high = Vector3.Max( a, b ).WithZ( 20000 );
		return course.Near( new BBox( low, high ) ).Select( p => p.Id ).Take( Limit ).ToList();
	}

	/// <summary>True when two changes write the same records.</summary>
	public static bool Same( Change a, Change b ) => a.Removed.SequenceEqual( b.Removed ) && a.Added.SequenceEqual( b.Added ) &&
		a.Terrain.SequenceEqual( b.Terrain ) && a.Hidden.SequenceEqual( b.Hidden ) && a.Shown.SequenceEqual( b.Shown );
}
