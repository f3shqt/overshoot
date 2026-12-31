namespace Overshoot;

public static class PieceShapes
{
	public static Facets FacetsOf( PieceKind kind )
	{
		var shell = new Shell();
		var size = PieceInfo.Of( kind ).Size;
		switch ( kind )
		{
			case PieceKind.Block:
			case PieceKind.HalfBlock: StructureShapes.AddBlock( shell, size ); break;
			case PieceKind.Deck: StructureShapes.AddDeck( shell, size ); break;
			case PieceKind.Wedge: SlopeShapes.AddRamp( shell, size, RampStyle.Wedge ); break;
			case PieceKind.LongRamp: SlopeShapes.AddRamp( shell, size, RampStyle.LongRamp ); break;
			case PieceKind.SmallBank: SlopeShapes.AddBank( shell, size, BankStyle.SmallBank ); break;
			case PieceKind.SurfBank: SlopeShapes.AddBank( shell, size, BankStyle.SurfBank ); break;
			case PieceKind.BankedTurn: BankedTurnShape.Add( shell ); break;
			case PieceKind.BoostStrip: PadShapes.AddBoostStrip( shell, size ); break;
			case PieceKind.JumpPad: PadShapes.AddJumpPad( shell, size ); break;
			case PieceKind.LaunchPad: PadShapes.AddLaunchPad( shell, size ); break;
			case PieceKind.Rebound: PadShapes.AddReboundPlate( shell, size ); break;
			default: throw new ArgumentOutOfRangeException( nameof( kind ), kind, "Imported models have no drawn shape" );
		}
		return shell.ToFacets();
	}
}
