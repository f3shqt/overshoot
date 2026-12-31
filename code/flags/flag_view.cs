namespace Overshoot;

/// <summary>Rings, gates and flag colours as this rider sees them. Friends have their own progress.</summary>
public sealed class FlagView : Component
{
	Course course;
	ZoneMarks marks;

	public void Setup( Course course )
	{
		this.course = course;
		marks = new( () => GameObject );
	}

	protected override void OnUpdate()
	{
		if ( course == null ) return;
		var reached = Session.Current?.Local?.Move?.Clock.Reached;
		bool Reached( int zone ) => reached?.Contains( zone ) == true;
		marks.Show( course.FlagZones, course.Ground, Reached );
		foreach ( var zone in course.FlagZones )
			if ( zone.Kind == PieceKind.CheckpointFlag ) Paint( zone.Id, Reached( zone.Id ) );
	}

	void Paint( int flag, bool reached )
	{
		var model = reached ? PieceArt.ReachedCheckpoint : PieceArt.ModelFor( PieceInfo.Of( PieceKind.CheckpointFlag ) );
		Dress( flag, model );
		if ( course.Find( flag ) is Piece piece && FlagZone.PartnerOf( piece, course.Find ) is Piece partner ) Dress( partner.Id, model );
	}

	static void Dress( int flag, Model model )
	{
		var body = CourseView.Current?.ObjectOf( flag )?.GetComponent<PieceTag>()?.Body;
		if ( body.IsValid() && body.Model != model ) body.Model = model;
	}
}
