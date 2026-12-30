namespace Overshoot;

/// <summary>Changes that turn two flags into a gate, and back.</summary>
public static class FlagPairs
{
	/// <summary>Null when these two can form a gate, otherwise a few words for the player.</summary>
	public static string Problem( Piece a, Piece b )
	{
		float width = FlagZone.GateWidth( a.Position, b.Position );
		return a.Kind != b.Kind ? "Link two flags of the same kind"
			: width < FlagZone.NarrowestGate ? "Too close together"
			: width > FlagZone.WidestGate ? "Too far apart"
			: null;
	}

	public static Change Link( Piece a, Piece b ) => new()
	{
		Removed = new[] { a, b }, Added = new[] { a with { Partner = b.Id }, b with { Partner = a.Id } }
	};

	public static Change Unlink( Piece a, Piece b ) => new()
	{
		Removed = new[] { a, b }, Added = new[] { a with { Partner = 0 }, b with { Partner = 0 } }
	};

	/// <summary>Two new flags as one request.</summary>
	public static Spot[] Planted( Spot a, Spot b )
	{
		var problem = Problem( a.Piece, b.Piece );
		return new[]
		{
			a with { Piece = a.Piece with { Id = -1, Partner = -2 }, Problem = a.Problem ?? problem },
			b with { Piece = b.Piece with { Id = -2, Partner = -1 }, Problem = b.Problem ?? problem }
		};
	}
}
