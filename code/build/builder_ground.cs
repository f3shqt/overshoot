namespace Overshoot;

public sealed partial class Builder
{
	const float WheelRadiusStep = 50, KeyRadiusStep = 100;
	const float DabAnswerSeconds = .6f;

	float brushRadius = 300;
	Vector3? brushCentre;
	bool painting;
	int stroke;
	float? flattenHeight;
	TimeUntil nextDabDue;
	RealTimeUntil dabAnswerDue;

	void GroundUpdate( GroundTool tool )
	{
		if ( Input.Pressed( "Rotate" ) ) StepBrushRadius();
		if ( Input.Pressed( "Delete" ) ) RemoveAimed();
		Hint = lessons.Tips( (BuildLessons.Size, "R  Brush size") );

		if ( !Input.Down( "Attack1" ) || !BuildView.AcceptsClicks ) StopPainting();
		var aim = CastFromEye( SeeThroughPieces );
		brushCentre = aim.Hit ? aim.Point : null;
		if ( !aim.Hit )
		{
			previews.HideOutline();
			return;
		}
		previews.ShowBrush( course.Ground, tool, aim.Point, brushRadius, aim.Distance );
		if ( Clicked ) StartPainting( aim.Point.z );
		// Each dab builds on the one before, so wait for the host to accept it. Give up waiting after a refusal.
		if ( painting && nextDabDue && dabAnswerDue ) Dab( tool, aim.Point );
	}

	static bool SeeThroughPieces( Piece piece ) => false;

	void ResizeBrush( float change ) => brushRadius = Math.Clamp( brushRadius + change, Grading.MinRadius, Grading.MaxRadius );

	void StepBrushRadius()
	{
		lessons.Practise( BuildLessons.Size );
		bool shrinking = Input.Down( "Run" );
		if ( shrinking && brushRadius <= Grading.MinRadius ) brushRadius = Grading.MaxRadius;
		else if ( !shrinking && brushRadius >= Grading.MaxRadius ) brushRadius = Grading.MinRadius;
		else ResizeBrush( shrinking ? -KeyRadiusStep : KeyRadiusStep );
	}

	void StartPainting( float height )
	{
		painting = true;
		stroke++;
		flattenHeight = MathF.Round( height / Ground.Step ) * Ground.Step;
		nextDabDue = 0;
	}

	void StopPainting()
	{
		painting = false;
		flattenHeight = null;
	}

	void Dab( GroundTool tool, Vector3 centre )
	{
		nextDabDue = Grading.SecondsBetweenDabs;
		var bodies = RiderBodies;
		var change = new Change
		{
			Terrain = Grading.Dab( course, tool, centre, brushRadius, flattenHeight ?? centre.z, bodies ),
			ShownScenery = tool == GroundTool.Restore ? Grading.RestorableRocks( course, centre, brushRadius, bodies ) : Array.Empty<int>()
		};
		if ( change.IsEmpty ) return;
		dabAnswerDue = DabAnswerSeconds;
		if ( !TrySubmit( change ) ) painting = false;
	}
}
