namespace Overshoot;

/// <summary>Banks joined end to end. The next one starts where the last one stops, pointing the same way and just as steep.</summary>
public static class Runs
{
	/// <summary>Ends closer than this are one joint.</summary>
	const float Together = .5f;

	/// <summary>One part before and after a change.</summary>
	public readonly record struct Step( Piece Before, Piece After )
	{
		public bool Moves => Before != After;
	}

	/// <summary>Runs lie level. A bank that was tilted stands on its own.</summary>
	public static bool CanJoin( Piece part ) => part.Info.Track != null && Placing.IsUpright( part.Rotation );

	/// <summary>Degrees, always a whole number of plate turns, so that a chain never drifts.</summary>
	static float YawOf( Rotation rotation )
	{
		float yaw = Placing.YawOf( rotation.Forward ), whole = MathF.Round( yaw / Placing.Degrees ) * Placing.Degrees;
		return MathF.Abs( yaw - whole ) < .1f ? whole : yaw;
	}

	static Rotation Upright( float yaw )
	{
		float quarters = yaw / 90;
		return quarters == MathF.Round( quarters ) ? Placing.Quarter( (int)quarters ) : Rotation.FromYaw( yaw ).Normal;
	}

	static Vector3 Turned( Vector3 offset, Rotation rotation ) => Placing.QuarterOf( rotation ) is >= 0 and var quarter ? Placing.Turn( offset, quarter ) : rotation * offset;

	public static Joint JointOf( Piece bank, bool end, float across )
	{
		var joint = bank.Info.Track.JointAt( end, across );
		return joint with { At = bank.Position + Turned( joint.At, bank.Rotation ), Yaw = YawOf( bank.Rotation ) + joint.Yaw };
	}

	/// <summary>The bank moved and turned so that one of its ends lies on this joint.</summary>
	public static Piece Held( Piece bank, bool end, float across, Joint on )
	{
		var mine = bank.Info.Track.JointAt( end, across );
		var rotation = Upright( on.Yaw - mine.Yaw );
		return bank with { Position = on.At - Turned( mine.At, rotation ), Rotation = rotation };
	}

	/// <summary>A straight bank with these settings instead, turned about its start and still resting where it did.</summary>
	public static Piece Bent( Piece straight, PieceSettings settings, float yaw )
	{
		float foot = -straight.Info.Track.Depth / 2;
		var start = JointOf( straight, false, foot );
		return Resting( Held( straight with { Settings = settings }, false, foot, start with { Yaw = start.Yaw + yaw } ), straight );
	}

	/// <summary>At the height the bank had before. An end that curves down lifts the rest instead of digging itself in.</summary>
	static Piece Resting( Piece bank, Piece before ) => bank with { Position = bank.Position.WithZ( before.Position.z ) };

	/// <summary>How many more banks like this a drag asks for, negative when it goes back past the start.</summary>
	public static int LengthsAlong( Track track, Vector3 drag )
	{
		var reach = track.Reach.WithZ( 0 );
		float lengths = Vector3.Dot( drag, reach.Normal ) / reach.Length;
		return (int)MathF.Round( Math.Clamp( lengths, 1 - Placing.Limit, Placing.Limit - 1 ) );
	}

	/// <summary>Two ridges meet in the middle. Anything else lines up at the foot of the face that both have.</summary>
	static float Meeting( PieceInfo mine, PieceInfo other ) => mine.Track.TwoSided && other.Track.TwoSided ? 0 : -mine.Track.Depth / 2;

	/// <summary>The bank carried on from the end of a run, or from its start. It bends as much as it did before.</summary>
	public static Piece Joined( Piece host, Piece bank, bool atEnd )
	{
		var (near, far) = atEnd ? (PieceSetting.StartRise, PieceSetting.EndRise) : (PieceSetting.EndRise, PieceSetting.StartRise);
		// Both are measured outwards, so the near one runs against the end it continues.
		int slope = host.Settings[atEnd ? PieceSetting.EndRise : PieceSetting.StartRise];
		int bend = bank.Settings[near] + bank.Settings[far];
		bank = bank with { Settings = bank.Info.Settled( bank.Settings.With( near, -slope ).With( far, slope + bend ) ) };
		return Held( bank, !atEnd, Meeting( bank.Info, host.Info ), JointOf( host, atEnd, Meeting( host.Info, bank.Info ) ) );
	}

	static bool Meet( Piece host, Piece next, bool atEnd )
	{
		var a = JointOf( host, atEnd, Meeting( host.Info, next.Info ) );
		var b = JointOf( next, !atEnd, Meeting( next.Info, host.Info ) );
		return (a.At - b.At).Length < Together && MathF.Abs( MathF.IEEERemainder( a.Yaw - b.Yaw, 360 ) ) < 1;
	}

	/// <summary>The bank that carries on from this end, if there is one.</summary>
	static Piece? Next( Course course, Piece bank, bool atEnd )
	{
		foreach ( var other in course.Near( JointOf( bank, atEnd, 0 ).At, bank.Info.Track.Depth / 2 + Together ) )
			if ( other.Id != bank.Id && CanJoin( other ) && Meet( bank, other, atEnd ) ) return other;
		return null;
	}

	/// <summary>Aiming anywhere along a finished run adds to the end that is closer to the crosshair.</summary>
	public static Piece Extended( Course course, Piece aimedAt, Piece bank, Vector3 aimed, IReadOnlySet<int> skip )
	{
		bool atEnd = (JointOf( aimedAt, true, 0 ).At - aimed).LengthSquared <= (JointOf( aimedAt, false, 0 ).At - aimed).LengthSquared;
		var last = aimedAt;
		var passed = new HashSet<int> { last.Id };
		while ( Next( course, last, atEnd ) is Piece next && skip?.Contains( next.Id ) != true && passed.Add( next.Id ) ) last = next;
		return Joined( last, bank, atEnd );
	}

	/// <summary>Change some banks and keep every run in one piece. The banks beyond the changed ones follow along,
	/// towards the end or towards the start. The changed ones come first.</summary>
	public static IReadOnlyList<Step> Rebuilt( Course course, IReadOnlyList<Piece> banks, Func<Piece, Piece> change, bool towardsEnd )
	{
		var chosen = banks.ToDictionary( p => p.Id );
		var done = new Dictionary<int, Piece>();
		void Walk( Piece from )
		{
			var before = from;
			var changed = change( from );
			var after = Held( changed, !towardsEnd, Meeting( changed.Info, changed.Info ), JointOf( from, !towardsEnd, Meeting( from.Info, from.Info ) ) );
			if ( IsAlone( from ) ) after = Resting( after, from );
			done[from.Id] = after;
			while ( Next( course, before, towardsEnd ) is Piece next && !done.ContainsKey( next.Id ) )
			{
				after = Joined( after, chosen.ContainsKey( next.Id ) ? change( next ) : next, towardsEnd );
				before = next;
				done[next.Id] = after;
			}
		}
		bool IsAlone( Piece bank ) => Next( course, bank, true ) == null && Next( course, bank, false ) == null;
		bool Follows( Piece bank )
		{
			var passed = new HashSet<int> { bank.Id };
			for ( var at = bank; Next( course, at, !towardsEnd ) is Piece previous && passed.Add( previous.Id ); at = previous )
				if ( chosen.ContainsKey( previous.Id ) ) return true;
			return false;
		}
		foreach ( var first in banks.Where( bank => !Follows( bank ) ) ) Walk( first );
		// What is left goes round in a circle.
		foreach ( var bank in banks )
			if ( !done.ContainsKey( bank.Id ) ) Walk( bank );
		var steps = banks.Concat( done.Keys.Where( id => !chosen.ContainsKey( id ) ).Select( id => course.Find( id ).Value ) ).Select( p => new Step( p, Kept( p, done[p.Id] ) ) );
		return steps.Where( step => chosen.ContainsKey( step.Before.Id ) || step.Moves ).ToArray();
	}

	/// <summary>Exactly the old part when it only came back to the same place with a rounding error.</summary>
	static Piece Kept( Piece before, Piece after ) =>
		before.Settings == after.Settings && before.Kind == after.Kind && (before.Position - after.Position).Length < .02f && MathF.Abs( MathF.IEEERemainder( YawOf( before.Rotation ) - YawOf( after.Rotation ), 360 ) ) < .1f ? before : after;
}
