namespace Overshoot;

internal sealed class WorkGrid
{
	const int CellsToEdge = 8;
	const float CellSize = 100, HeightAboveLevel = .3f;
	const float BaseLineHalfWidth = .45f, BaseViewDistance = 1500, MinViewDistance = 300;
	const float MinDropLineLength = 5, DropLineWidthScale = 3;
	const float GridAlpha = .4f, DropLineAlpha = .95f;
	static readonly Color Light = new( 1, .96f, .87f );

	readonly record struct Patch( int CellX, int CellY, float Level, float LineHalfWidth );

	readonly SurfaceLines lightLines, darkLines;
	readonly Stroke dropLine;
	Patch? drawnPatch;

	public WorkGrid( GameObject parent )
	{
		var root = Kit.Child( parent, "Working height", Vector3.Zero, Rotation.Identity );
		lightLines = new( root, "Light" );
		darkLines = new( root, "Dark" );
		dropLine = new( root, "Drop line" );
	}

	public void Hide()
	{
		lightLines.Hide();
		darkLines.Hide();
		dropLine.Hide();
		drawnPatch = null;
	}

	public void Show( Course course, Vector3 centre, float level, float viewDistance )
	{
		float lineHalfWidth = LineHalfWidthFrom( viewDistance );
		var patch = new Patch( (int)MathF.Round( centre.x / CellSize ), (int)MathF.Round( centre.y / CellSize ), level, lineHalfWidth );
		if ( patch != drawnPatch )
		{
			drawnPatch = patch;
			DrawPatch( patch );
		}
		DrawDropLine( course, centre.WithZ( level ), lineHalfWidth );
	}

	static float LineHalfWidthFrom( float viewDistance ) =>
		BaseLineHalfWidth * SurfaceLines.WidthScaleFor( MathF.Max( MinViewDistance, viewDistance ) / BaseViewDistance );

	void DrawPatch( Patch patch )
	{
		lightLines.Begin();
		darkLines.Begin();
		var middle = new Vector3( patch.CellX * CellSize, patch.CellY * CellSize, patch.Level + HeightAboveLevel );
		for ( int i = -CellsToEdge; i <= CellsToEdge; i++ )
		{
			float aside = i * CellSize;
			float reach = MathF.Sqrt( CellsToEdge * CellsToEdge - i * i + 1 ) * CellSize;
			DrawGridLine( middle + new Vector3( aside, -reach, 0 ), middle + new Vector3( aside, reach, 0 ), patch.LineHalfWidth );
			DrawGridLine( middle + new Vector3( -reach, aside, 0 ), middle + new Vector3( reach, aside, 0 ), patch.LineHalfWidth );
		}
		lightLines.End( Light.WithAlpha( GridAlpha ) );
		darkLines.End( Stroke.Ink.WithAlpha( GridAlpha ) );
	}

	void DrawGridLine( Vector3 from, Vector3 to, float halfWidth )
	{
		lightLines.Line( from, to, halfWidth );
		var aside = Vector3.Cross( Vector3.Up, to - from ).Normal * (halfWidth * 2);
		darkLines.Line( from + aside, to + aside, halfWidth );
	}

	void DrawDropLine( Course course, Vector3 from, float lineHalfWidth )
	{
		float groundHeight = course.Ground.IsSolid( from ) ? course.Ground.HeightAt( from ) : course.Preset.Water ?? course.Preset.KillZ;
		if ( from.z - groundHeight < MinDropLineLength ) dropLine.Hide();
		else dropLine.Draw( new[] { from, from.WithZ( groundHeight ) }, Light.WithAlpha( DropLineAlpha ), lineHalfWidth * DropLineWidthScale );
	}
}
