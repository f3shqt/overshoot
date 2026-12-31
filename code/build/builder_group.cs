namespace Overshoot;

/// <summary>Handles on several parts at once in the overhead editor. They turn and stretch as if they were one part.</summary>
public sealed partial class Builder
{
	/// <summary>Worked out once for every selection, because a large one takes too long to do each frame.</summary>
	sealed record Group( Piece[] Parts, bool Turns, bool Tilts, bool Stretches, IReadOnlyDictionary<Side, float[]> Shares )
	{
		public static Group Of( Course course, Piece[] parts )
		{
			bool turns = parts.Length > 1 && Editing.CanHang( parts );
			// Banks in a row have handles of their own, which keep the row joined through every bend.
			bool stretches = turns && !Editing.AllBanks( parts ) && Stretching.CanStretch( parts );
			var sides = stretches ? Side.All : Array.Empty<Side>();
			return new( parts, turns, parts.Length > 0 && Editing.CanTilt( course.WithMounted( parts.Select( p => p.Id ) ).ToArray() ), stretches, sides.ToDictionary( side => side, side => Stretching.Shares( parts, side ) ) );
		}
	}

	Group group;
	Side? pulledSide;

	Group EditedGroup => group?.Parts == edited ? group : group = Group.Of( course, edited );
	bool TurnsTogether => EditedGroup.Turns;
	bool StretchesTogether => EditedGroup.Stretches;
	IEnumerable<Side> ShownSides => EditedGroup.Shares.Where( side => side.Value.Length > 1 ).Select( side => side.Key );
	Side? SideUnderMouse => BuildView.Free && ShownHandles == HandleSet.Stretch ? Handles.SideAt( Mouse.Position, Editing.Bounds( wanted ), ShownSides ) : null;

	static string LabelOf( Side side, BBox box ) => $"{side.Setting}  {box.Size[side.Axis]:0}";

	void GrabSide( Side side )
	{
		if ( Handles.KnobOf( Editing.Bounds( edited ), side ) is not { } knob ) return;
		pulledSide = side;
		pullOffset = knob - Mouse.Position;
	}

	void PullSide( Side side )
	{
		var target = Mouse.Position + pullOffset;
		var box = Editing.Bounds( edited );
		float share = EditedGroup.Shares[side].MinBy( share => Handles.KnobOf( box, side, share ) is { } knob ? (knob - target).Length : float.MaxValue );
		var stretched = share == 1 ? new Change { Removed = edited, Added = edited } : Stretching.Stretched( course, edited, side, share );
		ProposeOnce( stretched );
		HandleLabel = LabelOf( side, Editing.Bounds( wanted ) );
	}
}
