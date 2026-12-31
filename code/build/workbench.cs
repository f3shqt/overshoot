namespace Overshoot;

internal sealed class Workbench
{
	public Session Session { get; set; }
	public Course Course { get; set; }
	public string Hint { get; set; } = "";
	public int Count { get; set; }

	public BuilderEye Eye { get; }
	public PlacementPlanner Planner { get; }
	public BuildLessons Lessons { get; } = new();
	public BuildPreviews Previews { get; } = new();
	public BBox[] RiderBodies => Session.Bodies().ToArray();

	public Workbench()
	{
		Eye = new( this );
		Planner = new( this );
	}

	public void ClearPreview()
	{
		Planner.Forget();
		Previews.HideAll();
		CourseView.Current?.Highlight( null );
	}

	public bool TrySubmit( Change change )
	{
		if ( change == null || change.IsEmpty ) return false;
		if ( Course.FindProblem( change, RiderBodies ) is string problem )
		{
			Session.Notify( problem );
			return false;
		}
		Session.Submit( change );
		return true;
	}

	public void RemoveAimed()
	{
		if ( Eye.AimedRock() is RockHit rock )
		{
			var aim = Eye.Cast();
			bool rockInFront = aim.PieceId == 0 || rock.Distance < aim.Distance;
			if ( rockInFront )
			{
				if ( TrySubmit( new Change { HiddenScenery = new[] { rock.Index } } ) ) Lessons.Practise( BuildLessons.ClearRock );
				return;
			}
		}
		if ( Eye.HoveredPieceId() is int hovered ) Remove( new[] { hovered } );
	}

	public void Remove( IEnumerable<int> ids )
	{
		var change = Editing.Remove( Course, ids );
		if ( change.Removed.Length > Change.MaxPieces ) Session.Notify( "Too many pieces at once" );
		else if ( TrySubmit( change ) ) Lessons.Practise( BuildLessons.Remove );
	}
}
