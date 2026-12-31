namespace Overshoot;

/// <summary>A part in hand: aim, preview, tap for one, drag for a line or an area.</summary>
public sealed partial class Builder
{
	readonly record struct PlanKey( Vector3 Point, Vector3 Normal, int Piece, Hand Hand, int Revision, int X, int Y );

	/// <summary>What a click would send right now, and why not when it would not.</summary>
	sealed class Plan
	{
		public Piece[] Pieces;
		public bool[] Good;
		public Change Change;
		public string Problem;
	}

	Plan plan;
	Aim lastAim;
	PlanKey planKey;
	TimeUntil recheck;
	bool dragging;
	Spot dragFrom;
	Vector3 dragPoint;
	(int X, int Y) dragCount;

	/// <summary>The crosshair against the records. A rock in the way counts as the ground it stands on.</summary>
	Aim Aimed( Func<Piece, bool> filter, bool plane = false )
	{
		var eye = Eye;
		var aim = plane && WorkPlane is float height ? Aiming.OnPlane( course, eye.Position, eye.Forward, BuildView.Reach, height, filter )
			: Aiming.Cast( course, eye.Position, eye.Forward, BuildView.Reach, filter );
		if ( AimedRock( out var where, out float distance ) < 0 || aim.Hit && aim.Distance <= distance ) return aim;
		where.z = course.Ground.Sample( where.x, where.y, out var normal );
		return Aim.OnGround( where, normal, eye.Position );
	}

	void PlaceUpdate()
	{
		var info = hand.Info;
		if ( Input.Pressed( "Duplicate" ) && !dragging && Hovered() is var id and not 0 )
		{
			Take( BuildItem.Remote );
			PickUp( new[] { id }, true );
			return;
		}
		if ( Input.Pressed( "Use" ) && !dragging && CanChangeHand && !AimsAtBoombox ) { OpenPanelForHand(); return; }
		if ( Input.Pressed( "Delete" ) && !dragging ) RemoveAimed();
		if ( info.Flag && !dragging ) LinkUpdate();
		if ( Input.Pressed( "Rotate" ) && !dragging ) Rotate( info.OnGrid );

		if ( dragging )
		{
			if ( BuildView.Free && info.Flag ) StretchGate();
			else if ( BuildView.Free ) Stretch();
		}
		else
		{
			bool lifts = WantsLift && info.OnGrid && plan != null;
			if ( !lifts ) EndLift();
			var aim = lifts ? LiftHand() : Aimed( Placing.Targets( hand.Kind ), info.OnGrid );
			if ( info.OnGrid ) ShowGrid( aim );
			else grid?.Hide();
			if ( !aim.Hit )
			{
				plan = null;
				planKey = default;
				HideGhosts();
			}
			else
			{
				var key = new PlanKey( Rounded( aim.Point ), aim.Normal, aim.Piece, hand, course.Revision, 0, 0 );
				if ( key != planKey || recheck )
				{
					var spot = Placing.At( course, aim, hand );
					bool same = plan?.Pieces.Length == 1 && plan.Pieces[0] == spot.Piece && planKey.Revision == key.Revision && !recheck;
					planKey = key;
					dragFrom = spot;
					dragPoint = aim.Point;
					lastAim = aim;
					if ( !same ) Consider( new[] { spot } );
				}
			}
			if ( Click && plan != null )
			{
				dragging = true;
				if ( lift != null && Eye.Forward.z < 0 ) dragPoint = MouseAtHeight( dragPoint.z );
				dragCount = (0, 0);
				gateEnd = null;
			}
		}

		// Letting go over a panel drops the line instead of building it unseen.
		if ( dragging && !Input.Down( "Attack1" ) && !BuildView.Free ) StepBack();
		else if ( dragging && !Input.Down( "Attack1" ) )
		{
			dragging = false;
			Count = 0;
			// Someone may have stepped into the line since it was last looked at.
			Consider( DragSpots() );
			if ( plan.Change != null )
			{
				bool drawn = plan.Pieces.Length > 1 || plan.Pieces[0].Settings != hand.Settings;
				if ( Send( plan.Change ) && drawn ) Learn( info.Flag ? "gate" : info.Zone ? "zone" : "line" );
			}
			else if ( plan.Problem != null ) session.Notify( plan.Problem );
			planKey = default;
		}

		Hint = dragging && Count > 1 ? $"{Count} parts"
			: linkFrom != 0 ? FlagTip( 0 )
			: plan?.Problem ?? Tips( ("hand", CanChangeHand ? "E  Change" : ""), ("rotate", "R  Rotate"), ("line", !info.Prop && !info.Zone ? "Drag for a line" : ""), ("zone", info.Zone ? "Drag to draw its size" : ""), ("gate", info.Flag ? "Drag for a gate" : "") );
	}

	/// <summary>The same key plays music there.</summary>
	bool AimsAtBoombox => course.Find( session.Local.AimPiece )?.Kind == PieceKind.Boombox;

	/// <summary>The parts of the current drag, the first one first.</summary>
	IReadOnlyList<Spot> DragSpots() => gateEnd is Spot end ? FlagPairs.Planted( dragFrom, end ) : Placing.Fill( course, dragFrom, dragCount.X, dragCount.Y );

	static Vector3 Rounded( Vector3 p ) => new( MathF.Round( p.x ), MathF.Round( p.y ), MathF.Round( p.z ) );

	void Rotate( bool square )
	{
		Learn( "rotate" );
		bool run = Input.Down( "Run" );
		// Parts on the grid go round in quarters either way. Plates and props turn finely, or faster with Run.
		if ( square ) hand = hand with { Quarters = Placing.Wrap( hand.Quarters + (run ? -1 : 1) ) };
		else hand = hand with { Fine = (hand.Fine + (run ? 3 : 1)) % 24 };
	}

	void Stretch()
	{
		var eye = Eye;
		var first = dragFrom.Piece;
		var up = first.Info.Pad ? first.Rotation.Up : Vector3.Up;
		var look = eye.Forward;
		float speed = Vector3.Dot( look, up ), gap = Vector3.Dot( dragPoint - eye.Position, up );
		// Looking past the horizon keeps the last length.
		if ( MathF.Abs( speed ) > .01f && gap / speed > 0 )
			dragCount = Placing.Counts( first, eye.Position + look * MathF.Min( gap / speed, BuildView.Reach ) - dragPoint );
		var key = planKey with { X = dragCount.X, Y = dragCount.Y, Revision = course.Revision };
		if ( key == planKey ) return;
		planKey = key;
		Consider( DragSpots() );
		Count = plan.Pieces.Length;
	}

	void Consider( IReadOnlyList<Spot> spots )
	{
		recheck = .25f;
		var good = new bool[spots.Count];
		var change = Placing.Settle( course, spots, session.Bodies().ToArray(), out var problem, good );
		plan = new() { Pieces = spots.Select( s => s.Piece ).ToArray(), Good = good, Change = change, Problem = problem };
		ShowGhosts( plan.Pieces, i => good[i] ? GhostLook.Valid : GhostLook.Invalid );
	}
}
