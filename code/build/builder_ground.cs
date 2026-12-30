namespace Overshoot;

/// <summary>The ground brushes. A held button sends a dab a few times a second, and undo takes the whole stroke back.</summary>
public sealed partial class Builder
{
	float radius = 300;
	Vector3? brushAt;
	bool painting;
	int stroke;
	float? flat;
	TimeUntil nextDab;
	RealTimeUntil dabWait;

	void Resize( float by ) => radius = Math.Clamp( radius + by, Grading.MinRadius, Grading.MaxRadius );

	void GroundUpdate( GroundTool tool )
	{
		if ( Input.Pressed( "Rotate" ) )
		{
			Learn( "size" );
			radius = Input.Down( "Run" ) ? (radius <= Grading.MinRadius ? Grading.MaxRadius : radius - 100) : radius >= Grading.MaxRadius ? Grading.MinRadius : radius + 100;
		}
		radius = Math.Clamp( radius, Grading.MinRadius, Grading.MaxRadius );
		if ( Input.Pressed( "Delete" ) ) RemoveAimed();
		Hint = Tips( ("size", "R  Brush size") );

		if ( !Input.Down( "Attack1" ) || !BuildView.Free ) { painting = false; flat = null; }
		var eye = Eye;
		// Builds do not hide the ground from the brush.
		var aim = Aiming.Cast( course, eye.Position, eye.Forward, BuildView.Reach, _ => false );
		brushAt = aim.Hit ? aim.Point : null;
		if ( !aim.Hit ) { ring?.Hide(); return; }
		ShowRing( aim.Point, tool, aim.Distance );
		if ( Click )
		{
			painting = true;
			stroke++;
			flat = MathF.Round( aim.Point.z / Ground.Step ) * Ground.Step;
			nextDab = 0;
		}
		// Each dab builds on the one before, so wait for the host to accept it. Give up waiting after a refusal.
		if ( !painting || !nextDab || !dabWait ) return;
		nextDab = Grading.Beat;
		var bodies = session.Bodies().ToArray();
		var change = new Change
		{
			Terrain = Grading.Brush( course, tool, aim.Point, radius, flat ?? aim.Point.z, bodies ),
			Shown = tool == GroundTool.Restore ? Grading.Rocks( course, aim.Point, radius, bodies ) : Array.Empty<int>()
		};
		if ( change.Empty ) return;
		dabWait = .6f;
		if ( !Send( change ) ) painting = false;
	}

	void ShowRing( Vector3 at, GroundTool tool, float distance )
	{
		if ( !ring.IsValid() ) ring = Sketch.On( Previews, "Brush" );
		ring.Begin();
		const int Sides = 72;
		var g = course.Ground;
		Vector3 P( int i, float r )
		{
			float a = i * MathF.Tau / Sides;
			var p = at + new Vector3( MathF.Cos( a ) * r, MathF.Sin( a ) * r, 0 );
			return p.WithZ( g.HeightAt( p ) + 2 );
		}
		for ( int i = 0; i < Sides; i++ )
		{
			ring.Line( P( i, radius ), P( i + 1, radius ), Width( 1.6f, distance ) );
			// Half strength is halfway in.
			if ( i % 3 == 0 ) ring.Line( P( i, radius / 2 ), P( i + 1, radius / 2 ), Width( .8f, distance ) );
		}
		ring.End( tool == GroundTool.Restore ? new Color( 1, .74f, .28f, .85f ) : new Color( .55f, 1, .84f, .85f ) );
	}
}
