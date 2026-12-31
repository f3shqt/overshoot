namespace Overshoot;

internal sealed class GroundBrush( Workbench bench ) : BuildTool( bench )
{
	const float WheelRadiusStep = 50, KeyRadiusStep = 100;
	const float DabAnswerSeconds = .6f;

	bool painting;
	float? flattenHeight;
	TimeUntil nextDabDue;
	RealTimeUntil dabAnswerDue;

	public GroundTool Tool { get; set; }
	public Vector3? Centre { get; private set; }
	public float Radius { get; private set; } = 300;
	/// <summary>Counts up with every press, so that one stroke is undone as a whole.</summary>
	public int Stroke { get; private set; }

	public override bool InGesture => painting;

	public override void Update()
	{
		if ( Input.Pressed( "Rotate" ) ) StepRadius();
		if ( Input.Pressed( "Delete" ) ) Bench.RemoveAimed();
		Bench.Hint = Bench.Lessons.Tips( (BuildLessons.Size, "R  Brush size") );

		if ( !Input.Down( "Attack1" ) || !Eye.AcceptsClicks ) EndGesture();
		var aim = Eye.Cast( SeeThroughPieces );
		Centre = aim.Hit ? aim.Point : null;
		if ( !aim.Hit )
		{
			Bench.Previews.HideOutline();
			return;
		}
		Bench.Previews.ShowBrush( Course.Ground, Tool, aim.Point, Radius, aim.Distance );
		if ( Eye.Clicked ) StartPainting( aim.Point.z );
		// Each dab builds on the one before, so wait for the host to accept it. Give up waiting after a refusal.
		if ( painting && nextDabDue && dabAnswerDue ) Dab( aim.Point );
	}

	static bool SeeThroughPieces( Piece piece ) => false;

	public void ResizeByWheel( float wheel ) => Resize( wheel > 0 ? WheelRadiusStep : -WheelRadiusStep );

	void Resize( float change ) => Radius = Math.Clamp( Radius + change, Grading.MinRadius, Grading.MaxRadius );

	void StepRadius()
	{
		Bench.Lessons.Practise( BuildLessons.Size );
		bool shrinking = Input.Down( "Run" );
		if ( shrinking && Radius <= Grading.MinRadius ) Radius = Grading.MaxRadius;
		else if ( !shrinking && Radius >= Grading.MaxRadius ) Radius = Grading.MinRadius;
		else Resize( shrinking ? -KeyRadiusStep : KeyRadiusStep );
	}

	void StartPainting( float height )
	{
		painting = true;
		Stroke++;
		flattenHeight = MathF.Round( height / Ground.Step ) * Ground.Step;
		nextDabDue = 0;
	}

	protected override void EndGesture()
	{
		painting = false;
		flattenHeight = null;
	}

	void Dab( Vector3 centre )
	{
		nextDabDue = Grading.SecondsBetweenDabs;
		var bodies = Bench.RiderBodies;
		var change = new Change
		{
			Terrain = Grading.Dab( Course, Tool, centre, Radius, flattenHeight ?? centre.z, bodies ),
			ShownScenery = Tool == GroundTool.Restore ? Grading.RestorableRocks( Course, centre, Radius, bodies ) : Array.Empty<int>()
		};
		if ( change.IsEmpty ) return;
		dabAnswerDue = DabAnswerSeconds;
		if ( !Bench.TrySubmit( change ) ) painting = false;
	}

	public void DabAnswered() => dabAnswerDue = 0;

	protected override void ClearPreview()
	{
		base.ClearPreview();
		Centre = null;
	}
}
