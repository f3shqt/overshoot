namespace Overshoot;

/// <summary>Moving, turning and copying sets of finished parts. Always worked out from the untouched originals,
/// so a set can be turned and stamped all day without drifting.</summary>
public static class Editing
{
	public const int Limit = Placing.Limit;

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

	/// <summary>The middle of a set at the height it stands on. Structures count before plates and props.</summary>
	public static Vector3 FootOf( IReadOnlyList<Piece> parts )
	{
		if ( Root( parts ) is Piece root && !KeepsAngle( root ) ) return root.Position;
		var box = StandingBounds( parts );
		return box.Center.WithZ( box.Mins.z );
	}

	/// <summary>The point a set turns round. However often the set is turned, this stays in the same place.</summary>
	public static Vector3 MiddleOf( IReadOnlyList<Piece> parts )
	{
		var hosts = parts.Where( p => p.Info.OnGrid ).DefaultIfEmpty( parts[0] ).ToArray();
		return hosts.Aggregate( Vector3.Zero, ( sum, p ) => sum + Solids.Bounds( p ).Center ) / hosts.Length;
	}

	/// <summary>Turned to an angle of its own, which no grid or neighbour may change.</summary>
	static bool KeepsAngle( Piece part ) => part.Info.OnGrid && Placing.QuarterOf( part.Rotation ) < 0 && !Runs.CanJoin( part );

	static BBox StandingBounds( IReadOnlyList<Piece> parts )
	{
		var solid = parts.Where( p => p.Info.Structure ).ToArray();
		return Bounds( solid.Length > 0 ? solid : parts );
	}

	/// <summary>Plates and props need a surface, so on their own they cannot hang in the air.</summary>
	public static bool CanHang( IReadOnlyList<Piece> parts )
	{
		var ids = parts.Select( p => p.Id ).ToHashSet();
		return parts.All( p => p.Info.OnGrid || ids.Contains( p.Mount ) );
	}

	/// <summary>True when nothing in the set stands on the ground or on a part outside the set.</summary>
	public static bool HangsInAir( Course course, IReadOnlyList<Piece> parts )
	{
		const float Touching = 1;
		var ids = parts.Select( p => p.Id ).ToHashSet();
		bool OnGround( Piece p ) => !KeepsAngle( p ) && p.Position.z <= Placing.Level( course.Ground, p.Info, p.Position, Math.Max( 0, Placing.QuarterOf( p.Rotation ) ) ) + Touching;
		bool OnPart( Piece p )
		{
			var box = Solids.Bounds( p );
			var under = new BBox( box.Mins + new Vector3( Touching, Touching, -Touching ), (box.Maxs - Touching).WithZ( box.Mins.z ) );
			return course.Near( under ).Any( other => other.Info.Structure && !ids.Contains( other.Id ) );
		}
		return CanHang( parts ) && !parts.Any( p => p.Info.OnGrid && (OnGround( p ) || OnPart( p )) );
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

	/// <summary>Any turn about any axis through the pivot.</summary>
	public static Piece[] Turned( IReadOnlyList<Piece> parts, Vector3 pivot, Vector3 axis, float degrees )
	{
		if ( degrees == 0 ) return parts.ToArray();
		var turn = Rotation.FromAxis( axis, degrees );
		return parts.Select( p => p with { Position = pivot + turn * (p.Position - pivot), Rotation = Placing.Tidied( turn * p.Rotation ) } ).ToArray();
	}

	/// <summary>Zones and the areas of flags are always level.</summary>
	public static bool CanTilt( IReadOnlyList<Piece> parts ) => CanHang( parts ) && !parts.Any( p => p.Info.Zone || p.Info.Flag );

	/// <summary>Quarter turns of a set round its own middle. It keeps its place between the grid lines.</summary>
	public static Piece[] TurnedTogether( IReadOnlyList<Piece> parts, int quarters )
	{
		var box = StandingBounds( parts );
		var turned = Turned( parts, MiddleOf( parts ), quarters );
		var off = (StandingBounds( turned ).Mins - box.Mins) / Placing.Grid;
		var shift = new Vector3( MathF.Round( off.x ) - off.x, MathF.Round( off.y ) - off.y, 0 ) * Placing.Grid;
		return Shifted( turned, shift );
	}

	/// <summary>The same part as another type, on the same spot.</summary>
	public static Piece Retyped( Piece part, PieceKind kind ) =>
		part with { Kind = kind, Settings = PieceInfo.Of( kind ).Converted( part.Info, part.Settings ) };

	/// <summary>Corners that can stay put while a part changes size. The foot of a ramp comes first.</summary>
	static readonly Vector3[] corners = { new( -1, -1, 0 ), new( -1, 1, 0 ), new( 1, -1, 0 ), new( 1, 1, 0 ) };

	/// <summary>Every way to change these parts, with whatever is fixed to them. The best way comes first. These parts
	/// lead every change, in this order.</summary>
	public static IEnumerable<Change> Changed( Course course, IReadOnlyList<Piece> parts, Func<Piece, Piece> change ) =>
		Ways( course, parts, change ).Select( steps => WithMounted( course, steps ) );

	/// <summary>The same change with the side opposite to the grip held still, whether or not there is room for it.</summary>
	public static Change Pulled( Course course, IReadOnlyList<Piece> parts, Func<Piece, Piece> change, Grip grip ) =>
		WithMounted( course, AllBanks( parts ) ? Runs.Rebuilt( course, parts, change, towardsEnd: grip.Edge != Edge.Start ) : KeepingCorner( parts, change, CornerOpposite( grip.Pull ) ) );

	static Vector3 CornerOpposite( Vector3 pull ) => new( pull.x < 0 ? 1 : -1, pull.y < 0 ? 1 : -1, 0 );

	public static bool AllBanks( IReadOnlyList<Piece> parts ) => parts.All( Runs.CanJoin );

	static IReadOnlyList<Runs.Step> KeepingCorner( IReadOnlyList<Piece> parts, Func<Piece, Piece> change, Vector3 corner ) =>
		parts.Select( p => new Runs.Step( p, Lined( p, change( p ), corner ) ) ).ToArray();

	/// <summary>Runs of banks stay joined. Other structures grow away from one corner, so they stay on the grid.</summary>
	static IEnumerable<IReadOnlyList<Runs.Step>> Ways( Course course, IReadOnlyList<Piece> parts, Func<Piece, Piece> change )
	{
		var corner = corners.Select( c => KeepingCorner( parts, change, c ) );
		if ( !AllBanks( parts ) ) return corner;
		bool Alters( PieceSetting end ) => parts.Any( p => change( p ).Settings[end] != p.Settings[end] );
		// The banks beyond an end that curves differently have to follow it. Otherwise the fewer that move, the better.
		var runs = new[] { true, false }.Select( towardsEnd => (Steps: Runs.Rebuilt( course, parts, change, towardsEnd ), Kinks: Alters( towardsEnd ? PieceSetting.StartRise : PieceSetting.EndRise )) );
		return runs.OrderBy( run => run.Kinks ).ThenBy( run => run.Steps.Count ).Select( run => run.Steps ).Concat( corner );
	}

	static Change WithMounted( Course course, IReadOnlyList<Runs.Step> steps )
	{
		var fixedTo = course.WithMounted( steps.Select( s => s.Before.Id ) ).Where( p => p.Mount != 0 ).ToLookup( p => p.Mount );
		var carried = steps.SelectMany( s => fixedTo[s.Before.Id].Select( p => new Runs.Step( p, Carried( p, s.Before, s.After ) ) ) );
		var all = steps.Concat( carried ).ToArray();
		return new Change { Removed = all.Select( s => s.Before ).ToArray(), Added = all.Select( s => s.After ).ToArray() };
	}

	/// <summary>The changed part, moved so that a structure keeps this corner.</summary>
	public static Piece Lined( Piece part, Piece changed, Vector3 corner )
	{
		if ( !changed.Info.OnGrid ) return changed;
		return changed with { Position = part.Position - part.Rotation * ((changed.Info.Size - part.Info.Size) / 2 * corner) };
	}

	/// <summary>A plate or prop that stays on the same face of its host. It keeps its place in the world as far as the
	/// face still reaches there.</summary>
	public static Piece Carried( Piece part, Piece host, Piece changed )
	{
		if ( host.Info == changed.Info ) return host.Pose == changed.Pose ? part : Follow( new[] { part }, host, changed )[0];
		// A bank can swing round under its plates. Everything else stays where it is.
		var tracks = (Old: host.Info.Track, New: changed.Info.Track);
		var frame = tracks.New == null ? changed : host;
		var toLocal = frame.Rotation.Inverse;
		var up = toLocal * part.Rotation.Up;
		var at = toLocal * (part.Position - frame.Position);
		var faces = Aiming.Shape( changed.Info ).SelectMany( hull => hull, ( hull, face ) => (Hull: hull, Face: face) );
		if ( tracks.New != null )
		{
			(at, var facing) = tracks.New.Matching( tracks.Old, at, up );
			// Every slice has its own face, and only the nearest one that faces the right way is in the right place.
			faces = faces.OrderBy( f => (f.Face.Nearest( at ) - at).Length + (1 - Vector3.Dot( f.Face.Normal, facing )) * tracks.New.Depth ).Take( 1 );
		}
		// Slices of a curve also have faces inside the part. The outermost one is the real one.
		var (hull, face) = faces
			.OrderByDescending( f => MathF.Round( Vector3.Dot( f.Face.Normal, up ), 3 ) ).ThenByDescending( f => MathF.Round( f.Face.Offset, 1 ) )
			.ThenBy( f => (f.Face.Nearest( at ) - at).LengthSquared ).First();
		var turn = part.Info.Pad ? Rotation.FromToRotation( up, face.Normal ) : Rotation.Identity;
		var pose = turn * toLocal * part.Rotation;
		var size = part.Info.Size / 2;
		var place = face.Nearest( at, axis => MathF.Abs( Vector3.Dot( pose.Forward, axis ) ) * size.x + MathF.Abs( Vector3.Dot( pose.Left, axis ) ) * size.y );
		// A triangle does not fill its own bounds.
		for ( int i = 0; i < 20 && !Aiming.WellOn( hull, face, place ); i++ ) place = Vector3.Lerp( place, face.Middle, .2f );
		return part with { Position = changed.Position + changed.Rotation * place, Rotation = (changed.Rotation * pose).Normal };
	}

	/// <summary>Turn steps in a full circle. Parts on the grid turn in quarters and stay on it, the rest in small steps.</summary>
	public static int StepsRound( PieceInfo info ) => info.OnGrid ? 4 : 360 / (int)Placing.Degrees;

	/// <summary>A part that points nowhere looks the same again after a quarter turn, or a half turn when it is long.</summary>
	public static bool LooksTurned( Piece part, int steps )
	{
		var info = part.Info;
		if ( !info.Directionless ) return true;
		int degrees = steps * 360 / StepsRound( info ), alike = info.Size.x == info.Size.y ? 90 : 180;
		return degrees % alike != 0;
	}

	public static Piece TurnedInPlace( Piece part, int steps )
	{
		if ( !part.Info.OnGrid )
			return part with { Rotation = (Rotation.FromAxis( part.Rotation.Up, Placing.Degrees * steps ) * part.Rotation).Normal };
		int quarter = Placing.QuarterOf( part.Rotation );
		if ( quarter < 0 ) return part with { Rotation = (Placing.Quarter( steps ) * part.Rotation).Normal };
		var turned = part with { Rotation = Placing.Quarter( quarter + steps ) };
		if ( steps % 2 == 0 ) return turned;
		// A side that is an odd number of grid squares long has its middle between two lines, the other does not.
		float between = (part.Info.Size.x - part.Info.Size.y) / 2 % Placing.Grid;
		var shift = new Vector3( -between, between, 0 ) * (quarter % 2 == 0 ? 1 : -1);
		return turned with { Position = part.Position + shift };
	}

	public static Piece[] Shifted( IReadOnlyList<Piece> parts, Vector3 by ) => parts.Select( p => p with { Position = p.Position + by } ).ToArray();

	/// <summary>Carry the whole set along with one of its parts.</summary>
	public static Piece[] Follow( IReadOnlyList<Piece> parts, Piece root, Piece target )
	{
		Piece Taken( Piece p ) => p with { Position = target.Position, Rotation = target.Rotation, Settings = target.Settings };
		int a = Placing.QuarterOf( root.Rotation ), b = Placing.QuarterOf( target.Rotation );
		if ( a >= 0 && b >= 0 )
			return Turned( parts, root.Position, b - a ).Select( p => p.Id == root.Id ? Taken( p ) : p with { Position = p.Position - root.Position + target.Position } ).ToArray();
		var turn = target.Rotation * root.Rotation.Inverse;
		return parts.Select( p => p.Id == root.Id ? Taken( p )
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
		if ( p.Info.OnGrid ) return new( p.Kind, facing, Fine: (int)MathF.Round( Placing.YawOf( Placing.Turn( forward, -facing ) ) / Placing.Degrees ), Settings: p.Settings );
		if ( p.Info.Prop )
		{
			float yaw = Placing.YawOf( forward ) - (p.Kind == PieceKind.Boombox ? 180 : 0);
			return new( p.Kind, 0, 0, (int)MathF.Round( yaw / Placing.Degrees ), p.Settings );
		}
		var up = p.Rotation.Up;
		var lead = Placing.Lead( up, facing );
		float angle = MathF.Atan2( Vector3.Dot( Vector3.Cross( lead, forward ), up ), Vector3.Dot( lead, forward ) ) * 180 / MathF.PI;
		return new( p.Kind, facing, 0, (int)MathF.Round( angle / Placing.Degrees ), p.Settings );
	}

	/// <summary>Where a carried set lands. Parts keep their IDs here. Use <see cref="Stamp"/> for the change.</summary>
	public static Piece[] Place( Course course, IReadOnlyList<Piece> parts, Aim aim, Hand hand, bool copy, out string problem )
	{
		var skip = copy ? null : parts.Select( p => p.Id ).ToHashSet();
		problem = null;
		Piece[] result;
		if ( Root( parts ) is Piece root && !KeepsAngle( root ) )
		{
			var spot = Placing.At( course, aim, hand with { Kind = root.Kind, Settings = root.Settings }, skip );
			problem = spot.Problem;
			result = Follow( parts, root, spot.Piece );
			var moved = result.First( p => p.Id == root.Id );
			if ( moved.Info != root.Info ) result = parts.Zip( result, ( before, after ) => before.Mount == root.Id ? Carried( before, root, moved ) : after ).ToArray();
			if ( !root.Info.OnGrid )
				result = result.Select( p => p.Id == root.Id ? p with { Mount = spot.Piece.Mount } : p ).ToArray();
			return result;
		}

		var solid = parts.Where( p => p.Info.Structure ).ToArray();
		var box = StandingBounds( parts );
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
				if ( !p.Info.Structure || KeepsAngle( p ) || p.Position.z > box.Mins.z + 51 ) continue;
				float level = Placing.Level( course.Ground, p.Info, p.Position + shift, Math.Max( 0, Placing.QuarterOf( p.Rotation ) ) );
				at.z = MathF.Max( at.z, level - (p.Position.z - box.Mins.z) );
			}
			if ( at.z == float.MinValue ) at.z = course.Ground.HeightAt( at );
		}
		result = Shifted( turned, at - pivot );

		// Plates that belong to something left behind need a new surface.
		var ids = parts.Select( p => p.Id ).ToHashSet();
		for ( int i = 0; i < result.Length; i++ )
		{
			var p = result[i];
			if ( p.Info.OnGrid || p.Mount != 0 && ids.Contains( p.Mount ) ) continue;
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

	/// <summary>Everything whose footprint touches a rectangle on the map, at any height. Zones are often larger than
	/// the course above them, so they have to be inside it.</summary>
	public static List<int> Range( Course course, Vector3 a, Vector3 b )
	{
		var low = Vector3.Min( a, b ).WithZ( -20000 );
		var high = Vector3.Max( a, b ).WithZ( 20000 );
		bool Inside( BBox part ) => part.Mins.x >= low.x && part.Mins.y >= low.y && part.Maxs.x <= high.x && part.Maxs.y <= high.y;
		return course.Near( new BBox( low, high ) ).Where( p => !p.Info.Zone || Inside( course.BoundsOf( p.Id ) ) ).Select( p => p.Id ).Take( Limit ).ToList();
	}

	/// <summary>True when the host accepted this request. New parts have been numbered in between.</summary>
	public static bool Answers( Change request, Change accepted )
	{
		static Piece Unnumbered( Piece p ) => p with { Id = 0, Mount = 0, Partner = 0 };
		return request.Removed.SequenceEqual( accepted.Removed ) && request.Added.Select( Unnumbered ).SequenceEqual( accepted.Added.Select( Unnumbered ) ) &&
			request.Terrain.SequenceEqual( accepted.Terrain ) && request.Hidden.SequenceEqual( accepted.Hidden ) && request.Shown.SequenceEqual( accepted.Shown );
	}
}
