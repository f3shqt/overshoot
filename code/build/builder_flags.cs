namespace Overshoot;

/// <summary>Gates: drag to place two flags at once, or link two that already stand.</summary>
public sealed partial class Builder
{
	Spot? gateEnd;
	int linkFrom;
	ZoneMarks zonePreviews;
	ZoneMarks ZonePreviews => zonePreviews ??= new( () => Previews );

	void StretchGate()
	{
		var aim = Aimed( Placing.Targets( hand.Kind ) );
		if ( !aim.Hit ) return;
		var key = planKey with { Point = Rounded( aim.Point ), Normal = aim.Normal, Piece = aim.Piece, Revision = course.Revision };
		if ( key == planKey ) return;
		planKey = key;
		var end = Placing.At( course, aim, hand );
		bool dragged = FlagZone.GateWidth( dragFrom.Piece.Position, end.Piece.Position ) >= FlagZone.NarrowestGate;
		gateEnd = dragged ? end : null;
		Consider( DragSpots() );
	}

	void LinkUpdate()
	{
		if ( linkFrom != 0 && course.Find( linkFrom ) == null ) linkFrom = 0;
		if ( !Input.Pressed( "LinkFlags" ) ) return;
		if ( course.Find( Hovered() ) is not { Info.Flag: true } flag )
		{
			session.Notify( linkFrom == 0 ? "Point at a flag" : "Point at another flag" );
			return;
		}
		if ( flag.Id == linkFrom ) linkFrom = 0;
		else if ( course.Find( linkFrom ) is Piece first ) FinishLink( first, flag );
		else if ( FlagZone.PartnerOf( flag, course.Find ) is Piece partner ) Send( FlagPairs.Unlink( flag, partner ) );
		else linkFrom = flag.Id;
	}

	void FinishLink( Piece first, Piece second )
	{
		if ( FlagPairs.Problem( first, second ) is { } problem )
		{
			session.Notify( problem );
			return;
		}
		linkFrom = 0;
		if ( Send( FlagPairs.Link( first, second ) ) ) Learn( "link" );
	}

	/// <summary>Rings and gates for whatever is in hand, or the gate that L would make next.</summary>
	void ShowZones()
	{
		var zones = course.Find( linkFrom ) is Piece first ? LinkPreview( first ) : FlagZone.Of( PreviewPieces, PreviewOrFinished );
		ZonePreviews.Show( zones, course.Ground, _ => false );
	}

	FlagZone[] LinkPreview( Piece first )
	{
		var aim = Aimed( null );
		var second = course.Find( aim.Piece ) is { Info.Flag: true } flag ? flag : first with { Position = aim.Point };
		return aim.Hit ? new[] { FlagZone.Around( first, second ) } : Array.Empty<FlagZone>();
	}

	Piece? PreviewOrFinished( int id )
	{
		foreach ( var p in PreviewPieces )
			if ( p.Id == id ) return p;
		return course.Find( id );
	}

	string FlagTip( int over )
	{
		if ( linkFrom != 0 ) return "L  Link to this flag";
		if ( course.Find( over ) is not { Info.Flag: true } flag ) return "";
		return FlagZone.PartnerOf( flag, course.Find ) == null ? Tips( ("link", "L  Link to another flag") ) : "L  Unlink";
	}
}
