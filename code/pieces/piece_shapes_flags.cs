namespace Overshoot;

/// <summary>Markers for a run. They face the rider who arrives along +X.</summary>
public static partial class PieceShapes
{
	static readonly Color32 ReachedHigh = Facets.Shade( Kit.Mint, -28 );
	static readonly Color32 WaitingHigh = Facets.Shade( Kit.Lamp, -28 );

	static void StartFlag( Shell shell )
	{
		FlagPole( shell, Kit.Mint );
		var pennant = new Cloth( Length: 34, Height: 34, Notch: -22, Columns: 8, Rows: 4 );
		Fly( shell, pennant, ( column, _ ) => column is 1 ? Kit.Ivory : Folded( column, Kit.Mint, ReachedHigh ) );
	}

	static void WaitingCheckpointFlag( Shell shell ) => CheckpointFlag( shell, Kit.Lamp, WaitingHigh );

	public static Facets ReachedCheckpointFlag()
	{
		var shell = new Shell();
		CheckpointFlag( shell, Kit.Mint, ReachedHigh );
		return shell.Finish();
	}

	static void CheckpointFlag( Shell shell, Color32 signal, Color32 fold )
	{
		FlagPole( shell, signal );
		var swallowtail = new Cloth( Length: 52, Height: 32, Notch: 14, Columns: 8, Rows: 4 );
		Fly( shell, swallowtail, ( column, _ ) => column is 1 ? Kit.Ivory : Folded( column, signal, fold ) );
	}

	static void FinishFlag( Shell shell )
	{
		FlagPole( shell, Kit.Ivory );
		var square = new Cloth( Length: 54, Height: 36, Notch: 0, Columns: 6, Rows: 4 );
		Fly( shell, square, ( column, row ) => (column + row) % 2 == 0 ? Kit.Ivory : Kit.Rubber );
	}

	static Color32 Folded( int column, Color32 signal, Color32 fold ) => column % 4 < 2 ? signal : fold;

	// ---- Flag construction ----

	const float PoleTop = 124, PoleRadius = 1.7f, FlagTop = 119;

	readonly record struct Cloth( float Length, float Height, float Notch, int Columns, int Rows );

	static void FlagPole( Shell shell, Color32 signal )
	{
		Prism( shell, Kit.Frame, Kit.Steel, Sheet.Clipped( Rect( 17, 17, -17 ), 6 ), 0, 3 );
		Prism( shell, Kit.Marine, Kit.Marine, Sheet.Clipped( Rect( 13, 13, -13 ), 5 ), 3, 7 );
		Prism( shell, signal, signal, Circle( Vector2.Zero, 6.5f, 8, .5f ), 7, 10 );
		Prism( shell, Kit.Frame, Kit.Frame, Circle( Vector2.Zero, 4, 8, .5f ), 10, 18 );
		Prism( shell, Kit.Steel, Kit.Steel, Circle( Vector2.Zero, PoleRadius, 8, .5f ), 18, PoleTop );
		Prism( shell, signal, signal, Circle( Vector2.Zero, 3.4f, 8, .5f ), PoleTop, PoleTop + 5 );
		foreach ( int x in new[] { -1, 1 } )
			foreach ( int y in new[] { -1, 1 } ) Bolt( shell, Level( 0 ), V( x * 9, y * 9 ), 1.5f, -7, -8 );
	}

	/// <summary>A rippling cloth that flies to the left of the pole.</summary>
	static void Fly( Shell shell, Cloth cloth, Func<int, int, Color32> tint )
	{
		const float thick = .9f, ripple = 3.4f, droop = 5;
		Vector3 At( int column, int row, float side )
		{
			float along = column / (float)cloth.Columns, down = row / (float)cloth.Rows;
			float reach = cloth.Length - cloth.Notch * (1 - MathF.Abs( 2 * down - 1 ));
			float swing = ripple * MathF.Sin( along * MathF.Tau * .85f ) * MathF.Sqrt( along );
			return new( swing + side * thick / 2, PoleRadius * .6f + along * reach, FlagTop - down * cloth.Height - droop * along * along );
		}
		for ( int i = 0; i < cloth.Columns; i++ )
			for ( int j = 0; j < cloth.Rows; j++ )
			{
				// Two triangles each, because a rippled cell is not flat.
				Vector3 Front( int x, int y ) => At( i + x, j + y, 1 );
				Vector3 Back( int x, int y ) => At( i + x, j + y, -1 );
				var paint = tint( i, j );
				shell.Add( paint, Front( 0, 1 ), Front( 1, 1 ), Front( 1, 0 ) );
				shell.Add( paint, Front( 0, 1 ), Front( 1, 0 ), Front( 0, 0 ) );
				shell.Add( paint, Back( 1, 0 ), Back( 1, 1 ), Back( 0, 1 ) );
				shell.Add( paint, Back( 0, 0 ), Back( 1, 0 ), Back( 0, 1 ) );
			}
		void Hem( (int Column, int Row) from, (int Column, int Row) to, Color32 paint )
		{
			Vector3 a = At( from.Column, from.Row, 1 ), b = At( to.Column, to.Row, 1 ), c = At( to.Column, to.Row, -1 ), d = At( from.Column, from.Row, -1 );
			shell.Add( paint, a, b, c );
			shell.Add( paint, a, c, d );
		}
		for ( int i = 0; i < cloth.Columns; i++ )
		{
			Hem( (i, 0), (i + 1, 0), tint( i, 0 ) );
			Hem( (i + 1, cloth.Rows), (i, cloth.Rows), tint( i, cloth.Rows - 1 ) );
		}
		for ( int j = 0; j < cloth.Rows; j++ )
		{
			Hem( (cloth.Columns, j), (cloth.Columns, j + 1), tint( cloth.Columns - 1, j ) );
			Hem( (0, j + 1), (0, j), tint( 0, j ) );
		}
	}

	/// <summary>An upright prism. The ring runs anticlockwise from above.</summary>
	static void Prism( Shell shell, Color32 side, Color32 top, Vector2[] ring, float low, float high ) =>
		Prism( shell, side, top, ring, ring, low, high );

	static void Prism( Shell shell, Color32 side, Color32 top, Vector2[] foot, Vector2[] head, float low, float high )
	{
		static Vector3 At( Vector2 p, float z ) => new( p.x, p.y, z );
		for ( int i = 0; i < foot.Length; i++ )
		{
			int j = (i + 1) % foot.Length;
			shell.Add( side, At( foot[i], low ), At( foot[j], low ), At( head[j], high ), At( head[i], high ) );
		}
		shell.Add( top, head.Select( p => At( p, high ) ).ToArray() );
		shell.Add( side, foot.Reverse().Select( p => At( p, low ) ).ToArray() );
	}
}
