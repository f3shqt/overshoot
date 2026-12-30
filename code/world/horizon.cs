namespace Overshoot;

/// <summary>Sky, sun, clouds, distant islands, sea and surf as plain triangles. No scene access.</summary>
internal static class Horizon
{
	/// <summary>Beyond the farthest island. The dome follows the camera.</summary>
	public const float DomeRadius = 42000, SeaRadius = 36000, Clip = 56000;
	const int Sides = 64;

	static Vector3 Ray( int i ) => Rotation.FromYaw( (i % Sides) * (360f / Sides) ).Forward;

	public static Facets Dome( SkyLook look )
	{
		var sky = new Facets();
		var sun = -look.Sun.Forward;
		for ( int i = 0; i < Sides; i++ )
		{
			var a = Ray( i ) * DomeRadius;
			var b = Ray( i + 1 ) * DomeRadius;
			void Band( float z, float h, Color32 low, Color32 high )
			{
				int first = sky.Vertices.Count;
				sky.Quad( a.WithZ( z ), a.WithZ( h ), b.WithZ( h ), b.WithZ( z ), low );
				foreach ( int k in new[] { first + 1, first + 2, first + 4 } )
				{
					var v = sky.Vertices[k];
					v.Color = high;
					sky.Vertices[k] = v;
				}
			}
			Band( -16000, -1400, look.Horizon, look.Horizon );
			Band( -1400, 7200, look.Horizon, look.Low );
			Band( 7200, 16500, look.Low, look.Mid );
			Band( 16500, 25000, look.Mid, look.High );
			sky.Face( a.WithZ( 25000 ), Vector3.Up * 31000, b.WithZ( 25000 ), look.High );
		}
		// A warm glow round the sun. It shares vertices with the gradient, so there is no visible ring.
		for ( int i = 0; i < sky.Vertices.Count; i++ )
		{
			var v = sky.Vertices[i];
			float glow = .8f / (1 + 22 * (v.Position.Normal - sun).LengthSquared);
			byte Warm( byte channel, int target ) => (byte)(channel + (target - channel) * glow);
			v.Color = new Color32( Warm( v.Color.r, 238 ), Warm( v.Color.g, 206 ), Warm( v.Color.b, 158 ), 255 );
			sky.Vertices[i] = v;
		}
		sky.ConstantLight();
		return sky;
	}

	public static Facets Sun( SkyLook look )
	{
		var disk = new Facets();
		var sun = -look.Sun.Forward;
		var centre = sun * (DomeRadius * .94f);
		var right = Vector3.Cross( sun, Vector3.Up ).Normal;
		var up = Vector3.Cross( right, sun );
		Vector3 Point( int i ) => centre + (right * MathF.Cos( i * MathF.Tau / 28 ) + up * MathF.Sin( i * MathF.Tau / 28 )) * 1500;
		for ( int i = 0; i < 28; i++ ) disk.Face( centre, Point( i ), Point( (i + 1) % 28 ), new Color32( 255, 241, 200, 255 ) );
		disk.ConstantLight();
		return disk;
	}

	static void Puff( Facets mesh, Vector3 centre, float rx, float ry, float h, float angle, Color32 under, Color32 edge, Color32 lit )
	{
		const int n = 8;
		Vector3 Point( int i, float r, float z )
		{
			float a = angle + (i % n) * (MathF.Tau / n);
			return centre + new Vector3( rx * (MathF.Cos( a ) * r + .18f * z), ry * MathF.Sin( a ) * r, h * z );
		}
		for ( int i = 0; i < n; i++ )
		{
			var a = Point( i, .65f, -.18f );
			var b = Point( i + 1, .65f, -.18f );
			var c = Point( i + 1, 1, .18f );
			var d = Point( i, 1, .18f );
			var e = Point( i + 1, .68f, .76f );
			var f = Point( i, .68f, .76f );
			int shade = i % 3 * 5 - 6;
			mesh.Face( centre - Vector3.Up * (h * .22f), b, a, under, shade );
			mesh.Quad( a, b, c, d, edge, shade );
			mesh.Quad( d, c, e, f, lit, shade );
			mesh.Face( f, e, centre + new Vector3( rx * .16f, 0, h ), lit, 12 );
		}
	}

	/// <summary>Cloud banks well outside the world, so they never hide a jump.</summary>
	public static Facets Banks( int seed )
	{
		var mesh = new Facets();
		var dice = new Dice( seed );
		for ( int i = 0; i < Sides; i += 3 )
		{
			var cloud = (Ray( i ) * dice.Range( 13500, 23500 )).WithZ( dice.Range( 3800, 8600 ) );
			var across = Ray( i + Sides / 4 );
			float broad = dice.Range( 850, 1500 );
			for ( int j = -2; j <= 2; j++ )
			{
				float size = 1.18f - Math.Abs( j ) * .24f;
				var root = cloud + across * (broad * j * .9f) + Ray( i ) * dice.Range( -340, 340 );
				Puff( mesh, root, broad * size, broad * size * .8f, dice.Range( 440, 860 ) * size, j * .18f,
					new( 146, 176, 190, 255 ), new( 184, 198, 198, 255 ), new( 222, 210, 184, 255 ) );
			}
		}
		mesh.ConstantLight();
		return mesh;
	}

	/// <summary>Hazy islands on the horizon. Above the clouds some of them float.</summary>
	public static Facets Peaks( WorldLook look, int seed )
	{
		var mesh = new Facets();
		var dice = new Dice( seed );
		float foot = look.Clouds ? look.Preset.KillZ - 500 : look.Preset.Water.Value - 40;
		for ( int i = 0; i < Sides; i++ )
		{
			bool here = dice.Unit() < look.Islands;
			float far = dice.Range( 19000, 27000 );
			var core = Ray( i ) * far;
			if ( !here ) continue;
			if ( look.Clouds && i % 2 == 0 )
			{
				float r = dice.Range( 700, 1500 );
				var top = core.WithZ( look.Preset.KillZ + dice.Range( 500, 2300 ) );
				Shard( mesh, top, r, dice.Range( .8f, 1.5f ) * r, i );
				continue;
			}
			for ( int j = 0; j < 4; j++ )
			{
				var root = (core + new Vector3( dice.Range( -1500, 1500 ), dice.Range( -1500, 1500 ), 0 )).WithZ( foot );
				var flat = root.WithZ( 0 );
				if ( flat.Length < 17500 ) root = (flat.Normal * 17500).WithZ( foot );
				mesh.Spike( root, new Vector3( dice.Range( -200, 200 ), dice.Range( -200, 200 ), dice.Range( 700, 2300 ) ),
					Vector3.Forward * dice.Range( 950, 2000 ), Vector3.Left * dice.Range( 950, 2000 ),
					j % 2 == 0 ? new Color32( 104, 142, 160, 255 ) : new Color32( 122, 156, 166, 255 ), 7 );
			}
		}
		return mesh;
	}

	static void Shard( Facets mesh, Vector3 top, float r, float deep, int seed )
	{
		const int n = 9;
		Vector3 Rim( int i, float scale, float z ) => top + new Vector3( MathF.Cos( i % n * MathF.Tau / n ), MathF.Sin( i % n * MathF.Tau / n ), 0 )
			* (r * scale * (.8f + .4f * Shape.Roll( i % n, seed, 5 ))) + Vector3.Up * z;
		for ( int i = 0; i < n; i++ )
		{
			int shade = i % 3 * 9 - 10;
			mesh.Face( top + Vector3.Up * (r * .07f), Rim( i, 1, 0 ), Rim( i + 1, 1, 0 ), new( 132, 172, 138, 255 ), shade );
			mesh.Quad( Rim( i, .72f, -deep * .45f ), Rim( i + 1, .72f, -deep * .45f ), Rim( i + 1, 1, 0 ), Rim( i, 1, 0 ), new( 118, 146, 160, 255 ), shade );
			mesh.Face( top - Vector3.Up * deep, Rim( i + 1, .72f, -deep * .45f ), Rim( i, .72f, -deep * .45f ), new( 102, 132, 150, 255 ), shade );
		}
	}

	static readonly (float Depth, Vector3 Tint)[] Shelf =
	{
		(-20, new( 134, 216, 182 )), (12, new( 118, 206, 176 )), (45, new( 82, 190, 172 )), (90, new( 58, 170, 168 )),
		(200, new( 48, 148, 162 )), (420, new( 42, 126, 152 ))
	};
	static readonly Vector3 Deep = new( 40, 116, 146 );

	static Color32 Water( float depth )
	{
		for ( int i = 1; i < Shelf.Length; i++ )
			if ( depth < Shelf[i].Depth )
				return Paint.Of( Vector3.Lerp( Shelf[i - 1].Tint, Shelf[i].Tint, Math.Clamp( (depth - Shelf[i - 1].Depth) / (Shelf[i].Depth - Shelf[i - 1].Depth), 0, 1 ) ) );
		return Paint.Of( Shelf[^1].Tint );
	}

	/// <summary>One sheet to the horizon. It also runs under the land, so a pit dug below sea level floods.</summary>
	public static Facets Sea( Ground ground, float level )
	{
		var mesh = new Facets();
		int n = ground.Cells / 2;
		Vector3 P( int x, int y ) => new( ground.X( x * 2 ), ground.X( y * 2 ), level );
		Color32 Tint( int x, int y ) => Water( level - ground.Base( x * 2, y * 2 ) + 14 * Shape.Noise( x * .31f, y * .31f, 23 ) );
		void Quad( Vector3 a, Vector3 b, Vector3 c, Vector3 d, Color32 ta, Color32 tb, Color32 tc, Color32 td, int shade )
		{
			int first = mesh.Vertices.Count;
			mesh.Quad( a, b, c, d, ta );
			var tints = new[] { ta, tb, tc, ta, tc, td };
			for ( int i = 0; i < 6; i++ )
			{
				var v = mesh.Vertices[first + i];
				v.Color = Facets.Shade( tints[i], shade );
				mesh.Vertices[first + i] = v;
			}
		}
		for ( int y = 0; y < n; y++ )
			for ( int x = 0; x < n; x++ )
				Quad( P( x, y ), P( x + 1, y ), P( x + 1, y + 1 ), P( x, y + 1 ), Tint( x, y ), Tint( x + 1, y ), Tint( x + 1, y + 1 ), Tint( x, y + 1 ),
					(int)(Shape.Roll( x, y, 9 ) * 7) - 3 );
		var edge = Water( 1000 );
		var far = Paint.Of( Deep );
		var scales = new[] { 1f, 1.5f, 2.4f, SeaRadius / ground.Extent };
		for ( int ring = 0; ring < scales.Length - 1; ring++ )
			for ( int side = 0; side < 4; side++ )
				for ( int i = -4; i < 4; i++ )
				{
					var turn = Rotation.FromYaw( side * 90 );
					Vector3 E( int k, float s ) => turn * (new Vector3( 1, k / 4f, 0 ) * ground.Extent * s) + Vector3.Up * level;
					var near = ring == 0 ? edge : far;
					Quad( E( i, scales[ring] ), E( i, scales[ring + 1] ), E( i + 1, scales[ring + 1] ), E( i + 1, scales[ring] ), near, far, far, near, 0 );
				}
		mesh.ConstantLight();
		return mesh;
	}

	/// <summary>A pale line where the ground meets the water and a broken ripple outside it.</summary>
	public static Facets Surf( Ground ground, float level )
	{
		var mesh = new Facets();
		var foam = new Color32( 204, 224, 206, 255 );
		var ripple = new Color32( 132, 204, 184, 255 );
		for ( int y = 0; y < ground.Cells; y++ )
			for ( int x = 0; x < ground.Cells; x++ )
			{
				float low = float.MaxValue, high = float.MinValue;
				for ( int k = 0; k < 4; k++ )
				{
					float h = ground.Height( x + (k & 1), y + (k >> 1) );
					low = MathF.Min( low, h );
					high = MathF.Max( high, h );
				}
				if ( low > level || high < level - 40 ) continue;
				Vector3 V( int i, int j ) => new( ground.X( x + i ), ground.X( y + j ), ground.Height( x + i, y + j ) );
				foreach ( var tri in new[] { new[] { V( 0, 0 ), V( 1, 0 ), V( 1, 1 ) }, new[] { V( 0, 0 ), V( 1, 1 ), V( 0, 1 ) } } )
				{
					Band( tri, p => level + 1 - p.z, p => 6 + 5 * Shape.Noise( p.x / 170, p.y / 170, 61 ), 0, foam );
					Band( tri, p => level - 19 - p.z, p => 6 * Shape.Noise( p.x / 260, p.y / 260, 62 ), 0, ripple );
				}
			}
		mesh.ConstantLight();
		return mesh;

		// Keep the part of a ground triangle whose depth is between the two limits, and lay it flat on the water.
		void Band( Vector3[] tri, Func<Vector3, float> depth, Func<Vector3, float> width, int shade, Color32 tint )
		{
			var a = Cut( tri.ToList(), depth );
			var b = Cut( a, p => width( p ) - depth( p ) );
			for ( int i = 1; i < b.Count - 1; i++ )
			{
				Vector3 p = b[0].WithZ( level + .7f ), q = b[i].WithZ( level + .7f ), r = b[i + 1].WithZ( level + .7f );
				if ( Vector3.Cross( q - p, r - p ).z > .5f ) mesh.Face( p, q, r, tint, shade );
			}
		}
		static List<Vector3> Cut( List<Vector3> poly, Func<Vector3, float> keep )
		{
			var kept = new List<Vector3>();
			for ( int i = 0; i < poly.Count; i++ )
			{
				var p = poly[i];
				var q = poly[(i + 1) % poly.Count];
				float a = keep( p ), b = keep( q );
				if ( a >= 0 ) kept.Add( p );
				if ( a >= 0 != b >= 0 ) kept.Add( Vector3.Lerp( p, q, a / (a - b) ) );
			}
			return kept;
		}
	}

	/// <summary>Billowing cloud floor for the floating islands. The tops stay under the recovery height.</summary>
	public static Facets CloudSea( float level )
	{
		var mesh = new Facets();
		var lit = new Vector3( 222, 210, 188 );
		var cool = new Vector3( 136, 168, 190 );
		float Height( float x, float y )
		{
			float a = 1 - MathF.Abs( Shape.Noise( x / 1500, y / 1500, 7 ) ), b = 1 - MathF.Abs( Shape.Noise( x / 620, y / 620, 8 ) );
			return level - 420 + 270 * a * a + 150 * b * b;
		}
		void Sheet( float step, int from, int to )
		{
			for ( int y = -to; y < to; y++ )
				for ( int x = -to; x < to; x++ )
				{
					if ( x >= -from && x < from && y >= -from && y < from ) continue;
					Vector3 V( int i, int j )
					{
						// Lattice points wander a little so no straight rows show.
						float px = (x + i + .3f * (Shape.Roll( x + i, y + j, 31 ) - .5f) * (Math.Abs( x + i ) == from || Math.Abs( y + j ) == from || Math.Abs( x + i ) == to || Math.Abs( y + j ) == to ? 0 : 1)) * step;
						float py = (y + j + .3f * (Shape.Roll( x + i, y + j, 32 ) - .5f) * (Math.Abs( x + i ) == from || Math.Abs( y + j ) == from || Math.Abs( x + i ) == to || Math.Abs( y + j ) == to ? 0 : 1)) * step;
						return new Vector3( px, py, Height( px, py ) );
					}
					Vector3 a = V( 0, 0 ), b = V( 1, 0 ), c = V( 1, 1 ), d = V( 0, 1 );
					foreach ( var (p, q, r) in new[] { (a, b, c), (a, c, d) } )
					{
						var n = Vector3.Cross( q - p, r - p ).Normal;
						float light = Math.Clamp( .5f + ((p.z + q.z + r.z) / 3 - level + 230) / 420 + (n.x * -.5f + n.y * .6f) * .5f, 0, 1 );
						mesh.Face( p, q, r, Paint.Of( Vector3.Lerp( cool, lit, light ) ) );
					}
				}
		}
		Sheet( 400, 0, 31 );
		Sheet( 1600, 7, 23 );
		mesh.ConstantLight();
		return mesh;
	}
}
