namespace Overshoot;

/// <summary>What the player did, kept for undo. Anything too large for one message is sent as several changes and
/// still counts as one step.</summary>
public sealed partial class Builder
{
	sealed class UndoStep
	{
		public readonly List<Change> Changes = new();
		public int Stroke = NoStroke;
	}

	/// <summary>A change on its way to the host. Undone work has no step, because it is not remembered again.</summary>
	readonly record struct Sent( Change Change, UndoStep Step );

	const int UndoLimit = 50, NoStroke = -1;
	/// <summary>Slower than the host's allowance for one player's edits.</summary>
	const float BatchBeat = 1 / 30f;
	readonly List<UndoStep> history = new();
	readonly Queue<Sent> batches = new();
	readonly List<Sent> sent = new();
	TimeUntil nextBatch;

	/// <summary>Why this cannot be done right now, or null.</summary>
	string ProblemWith( Change change ) =>
		change.Batches().All( batch => batch.Fits ) ? course.Check( change, session.Bodies().ToArray() ) : "Too much to change at once";

	/// <summary>Check with fresh positions and send. The host still has the last word.</summary>
	bool Send( Change change )
	{
		if ( change == null || change.Empty ) return false;
		if ( ProblemWith( change ) is { } problem ) { session.Notify( problem ); return false; }
		var step = new UndoStep();
		foreach ( var batch in change.Batches() ) batches.Enqueue( new( batch, step ) );
		SendNextBatch();
		return true;
	}

	void SendNextBatch()
	{
		if ( batches.Count == 0 || !nextBatch ) return;
		nextBatch = batches.Count > 1 ? BatchBeat : 0;
		var next = batches.Dequeue();
		// Someone may have built here since the first batch went out.
		if ( course.Check( next.Change, session.Bodies().ToArray() ) is { } problem )
		{
			batches.Clear();
			session.Notify( problem );
			return;
		}
		sent.Add( next );
		session.Submit( next.Change );
	}

	void ForgetEverything()
	{
		history.Clear();
		batches.Clear();
		sent.Clear();
	}

	void Accepted( Change change )
	{
		if ( change == null || !session.Local.IsValid() || change.Author != session.Local.Slot ) return;
		if ( change.Terrain.Length > 0 ) dabWait = 0;
		int answered = sent.FindIndex( s => Editing.Answers( s.Change, change ) );
		var step = answered < 0 ? new UndoStep() : sent[answered].Step;
		if ( answered >= 0 ) sent.RemoveAt( answered );
		if ( step == null ) return;

		if ( step.Changes.Count == 0 && change.Added.Length > 0 )
		{
			var sound = Sound.Play( "sounds/factory/clamp.sound", change.Added[0].Position );
			if ( sound.IsValid() ) sound.Volume = .35f;
		}
		bool dab = change.Added.Length + change.Removed.Length + change.Hidden.Length == 0;
		if ( dab )
		{
			step.Stroke = stroke;
			if ( history.Count > 0 && history[^1].Stroke == stroke && Grading.Merge( history[^1].Changes[0], change ) is { } whole )
			{
				history[^1].Changes[0] = whole;
				return;
			}
		}
		step.Changes.Add( change );
		if ( !history.Contains( step ) ) history.Add( step );
		if ( history.Count > UndoLimit ) history.RemoveAt( 0 );
	}

	void Undo()
	{
		if ( dragging || boxing || painting || carried != null ) { StepBack(); return; }
		batches.Clear();
		if ( history.Count == 0 ) { session.Notify( "Nothing to undo" ); return; }
		var back = history[^1].Changes.AsEnumerable().Reverse().Select( c => c.Inverse() ).Where( c => !c.Empty ).ToArray();
		history.RemoveAt( history.Count - 1 );
		if ( back.Length == 0 ) return;
		if ( course.Check( back[0], session.Bodies().ToArray() ) is { } problem ) { session.Notify( $"Can't undo that. {problem}" ); return; }
		foreach ( var change in back ) batches.Enqueue( new( change, null ) );
		SendNextBatch();
	}
}
