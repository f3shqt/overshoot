using System.Globalization;
using System.IO;
using System.Text;
using Overshoot;

/// <summary>Drawn shapes against the collision hulls. Set ART_OUT to a folder to export the meshes for Blender.</summary>
public static class ArtChecks
{
	/// <summary>Highest solid point of the hulls at x, y, or null outside them.</summary>
	static float? HullTop( List<(Vector3 A, Vector3 B, Vector3 C)> faces, float x, float y ) => Highest( faces, x, y );

	static float? Highest( IEnumerable<(Vector3 A, Vector3 B, Vector3 C)> faces, float x, float y )
	{
		float? best = null;
		foreach ( var (a, b, c) in faces )
		{
			float d = (b.x - a.x) * (c.y - a.y) - (c.x - a.x) * (b.y - a.y);
			if ( MathF.Abs( d ) < 1e-6f ) continue;
			float u = ((x - a.x) * (c.y - a.y) - (c.x - a.x) * (y - a.y)) / d;
			float v = ((b.x - a.x) * (y - a.y) - (x - a.x) * (b.y - a.y)) / d;
			if ( u < -1e-4f || v < -1e-4f || u + v > 1.0001f ) continue;
			float z = a.z + (b.z - a.z) * u + (c.z - a.z) * v;
			if ( !best.HasValue || z > best ) best = z;
		}
		return best;
	}

	static List<(Vector3, Vector3, Vector3)> UpperFaces( Vector3[][] hulls )
	{
		var faces = new List<(Vector3, Vector3, Vector3)>();
		foreach ( var p in hulls )
			for ( int i = 0; i < p.Length; i++ )
				for ( int j = i + 1; j < p.Length; j++ )
					for ( int k = j + 1; k < p.Length; k++ )
					{
						var n = Vector3.Cross( p[j] - p[i], p[k] - p[i] ).Normal;
						if ( n.z < 0 ) n = -n;
						if ( n.z > .01f && p.All( q => Vector3.Dot( q - p[i], n ) < .02f ) ) faces.Add( (p[i], p[j], p[k]) );
					}
		return faces;
	}

	public static void Run( Check c )
	{
		string folder = Environment.GetEnvironmentVariable( "ART_OUT" );
		var clock = System.Diagnostics.Stopwatch.StartNew();
		foreach ( var info in PieceInfo.All ) PieceShapes.Lines( info.Kind, true );
		c.Note( $"every shape once: {clock.ElapsedMilliseconds} ms" );
		foreach ( var info in PieceInfo.All )
		{
			string name = info.Name;
			var skin = PieceShapes.Make( info.Kind );
			var tris = PieceShapes.Triangles( skin ).ToList();
			c.That( tris.Count > 10, $"{name} has a mesh" );
			c.Note( $"{name}: {tris.Count} triangles" );
			if ( folder != null ) Export( Path.Combine( folder, $"{info.Icon}.json" ), tris );

			c.That( skin.Vertices.All( v => v.Position.IsFinite && v.Normal.IsFinite ), $"{name} is finite" );
			float x = info.Size.x / 2, y = info.Size.y / 2, z = info.Size.z;
			c.That( skin.Vertices.All( v => MathF.Abs( v.Position.x ) <= x + .1f && MathF.Abs( v.Position.y ) <= y + .1f && v.Position.z >= -.1f && v.Position.z <= z + .1f ), $"{name} stays inside its bounds" );
			int thin = 0, turned = 0;
			foreach ( var (a, b, d, n, _) in tris )
			{
				var cross = Vector3.Cross( b - a, d - a );
				if ( cross.Length < .001f ) thin++;
				else if ( Vector3.Dot( cross.Normal, n ) < .9f ) { turned++; c.Note( $"{a} {b} {d} area {cross.Length / 2}" ); }
			}
			c.That( thin == 0, $"{name} has {thin} degenerate faces" );
			c.That( turned == 0, $"{name} has {turned} faces against their normal" );
			var lines = PieceShapes.Lines( info.Kind, true );
			if ( folder != null ) Export( Path.Combine( folder, $"lines_{info.Icon}.json" ), PieceShapes.Triangles( lines ).ToList() );
			c.That( lines.Vertices.Count > 0 && lines.Vertices.All( v => v.Position.IsFinite && v.Normal.IsFinite ), $"{name} outline" );
			if ( info.Prop ) continue;

			var up = tris.Where( t => t.N.z > .05f ).Select( t => (t.A, t.B, t.C) ).ToList();
			var down = tris.Where( t => t.N.z < -.05f ).Select( t => (t.A, t.B, t.C) ).ToList();
			var hull = UpperFaces( info.Hulls );
			int holes = 0, off = 0, floor = 0;
			float worst = 0;
			for ( float px = -x + .37f; px < x; px += info.Size.x / 41 )
				for ( float py = -y + .41f; py < y; py += info.Size.y / 43 )
				{
					var want = HullTop( hull, px, py );
					if ( !want.HasValue ) continue;
					var got = Highest( up, px, py );
					if ( !got.HasValue )
					{
						// The clipped corners of a pad are the one place where the hull is larger.
						if ( !info.Pad || MathF.Abs( px ) + MathF.Abs( py ) < x + y - 20 ) holes++;
						continue;
					}
					if ( info.Pad ) { if ( got > 4.01f || got < .5f ) off++; continue; }
					worst = MathF.Max( worst, MathF.Abs( got.Value - want.Value ) );
					if ( MathF.Abs( got.Value - want.Value ) > .05f ) off++;
					if ( !Highest( down, px, py ).HasValue ) floor++;
				}
			c.That( holes == 0, $"{name} has {holes} holes in its top" );
			c.That( off == 0, $"{name} leaves the riding surface at {off} points, worst {worst}" );
			c.That( floor == 0, $"{name} has {floor} holes underneath" );
			if ( info.Structure )
			{
				int proud = skin.Vertices.Count( v => HullTop( hull, v.Position.x * .9999f, v.Position.y * .9999f ) is { } top && v.Position.z > top + .05f );
				c.That( proud == 0, $"{name} has {proud} corners above the hull" );
			}
		}

		// A strip must join the next one: same height, same colours on both ends.
		var strip = PieceShapes.Triangles( PieceShapes.Make( PieceKind.BoostStrip ) ).Where( t => t.N.z > .99f ).ToList();
		string Seam( float x ) => string.Join( " ", Enumerable.Range( 0, 57 ).Select( i => i - 28.1f ).Select( y =>
			strip.Where( t => Highest( new[] { (t.A, t.B, t.C) }, x, y ).HasValue ).Select( t => $"{t.Tint.r}" ).FirstOrDefault() ?? "gap" ) );
		c.That( Seam( -49.98f ) == Seam( 49.98f ) && !Seam( 49.98f ).Contains( "gap" ), "strips tile end to end" );
		c.That( strip.All( t => MathF.Abs( t.A.z - PieceShapes.StripTop ) < .01f ), "a strip has no step" );

		// The turn opens level with a straight at both ends.
		foreach ( float end in new[] { 0f, 1 } )
			for ( float r = 0; r <= 1; r += .1f ) c.Near( BankedTurn.Point( end, r ).z, 0, .001f, "turn end is flush" );
	}

	static void Export( string file, List<(Vector3 A, Vector3 B, Vector3 C, Vector3 N, Color32 Tint)> tris )
	{
		var text = new StringBuilder( "[" );
		string F( float v ) => v.ToString( "0.####", CultureInfo.InvariantCulture );
		foreach ( var (a, b, c, _, tint) in tris )
		{
			if ( text.Length > 1 ) text.Append( ",\n" );
			text.Append( $"[{F( a.x )},{F( a.y )},{F( a.z )},{F( b.x )},{F( b.y )},{F( b.z )},{F( c.x )},{F( c.y )},{F( c.z )},{tint.r},{tint.g},{tint.b}]" );
		}
		File.WriteAllText( file, text.Append( ']' ).ToString() );
	}
}
