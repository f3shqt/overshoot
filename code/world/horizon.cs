namespace Overshoot;

internal static class Horizon
{
	public const float FarClip = 56000;
	const float DomeRadius = 42000, SunDiscRadius = 1500;
	const float MinIslandDistance = 17500;
	const int Bearings = 64;

	static Vector3 DirectionOf( int bearing ) => Rotation.FromYaw( (bearing % Bearings) * (360f / Bearings) ).Forward;

	public static Facets Dome( SkyLook look )
	{
		const float topBandHeight = 25000, zenithHeight = 31000;
		var dome = new Facets();
		for ( int i = 0; i < Bearings; i++ )
		{
			Vector3 left = DirectionOf( i ) * DomeRadius, right = DirectionOf( i + 1 ) * DomeRadius;
			void Band( float bottom, float top, Color32 low, Color32 high ) =>
				dome.GradientQuad( left.WithZ( bottom ), left.WithZ( top ), right.WithZ( top ), right.WithZ( bottom ), low, high, high, low );

			Band( -16000, -1400, look.Horizon, look.Horizon );
			Band( -1400, 7200, look.Horizon, look.Low );
			Band( 7200, 16500, look.Low, look.Mid );
			Band( 16500, topBandHeight, look.Mid, look.High );
			dome.Face( left.WithZ( topBandHeight ), Vector3.Up * zenithHeight, right.WithZ( topBandHeight ), look.High );
		}
		AddSunGlow( dome, -look.SunlightDirection.Forward );
		dome.LightEvenly();
		return dome;
	}

	static void AddSunGlow( Facets dome, Vector3 towardsSun )
	{
		for ( int i = 0; i < dome.Vertices.Count; i++ )
		{
			var vertex = dome.Vertices[i];
			float glow = .8f / (1 + 22 * (vertex.Position.Normal - towardsSun).LengthSquared);
			byte Warm( byte channel, int target ) => (byte)(channel + (target - channel) * glow);
			dome.Recolour( i, new Color32( Warm( vertex.Color.r, 238 ), Warm( vertex.Color.g, 206 ), Warm( vertex.Color.b, 158 ), 255 ) );
		}
	}

	public static Facets SunDisc( SkyLook look )
	{
		const int sides = 28;
		var disc = new Facets();
		var towardsSun = -look.SunlightDirection.Forward;
		var centre = towardsSun * (DomeRadius * .94f);
		var right = Vector3.Cross( towardsSun, Vector3.Up ).Normal;
		var up = Vector3.Cross( right, towardsSun );
		Vector3 RimPoint( int i ) => centre + (right * MathF.Cos( i * MathF.Tau / sides ) + up * MathF.Sin( i * MathF.Tau / sides )) * SunDiscRadius;
		for ( int i = 0; i < sides; i++ ) disc.Face( centre, RimPoint( i ), RimPoint( (i + 1) % sides ), new Color32( 255, 241, 200, 255 ) );
		disc.LightEvenly();
		return disc;
	}

	public static Facets CloudBanks( int seed )
	{
		var mesh = new Facets();
		var dice = new Dice( seed );
		for ( int bearing = 0; bearing < Bearings; bearing += 3 )
		{
			var outward = DirectionOf( bearing );
			var across = DirectionOf( bearing + Bearings / 4 );
			var bank = (outward * dice.Range( 13500, 23500 )).WithZ( dice.Range( 3800, 8600 ) );
			float radius = dice.Range( 850, 1500 );
			for ( int puff = -2; puff <= 2; puff++ )
			{
				float size = 1.18f - Math.Abs( puff ) * .24f;
				var centre = bank + across * (radius * puff * .9f) + outward * dice.Range( -340, 340 );
				AddPuff( mesh, centre, new Vector3( radius * size, radius * size * .8f, dice.Range( 440, 860 ) * size ), puff * .18f );
			}
		}
		mesh.LightEvenly();
		return mesh;
	}

	static void AddPuff( Facets mesh, Vector3 centre, Vector3 size, float turn )
	{
		const int sides = 8;
		Color32 underside = new( 146, 176, 190, 255 ), edge = new( 184, 198, 198, 255 ), sunlit = new( 222, 210, 184, 255 );
		Vector3 RingPoint( int i, float radius, float height )
		{
			float angle = turn + (i % sides) * (MathF.Tau / sides);
			return centre + new Vector3( size.x * (MathF.Cos( angle ) * radius + .18f * height), size.y * MathF.Sin( angle ) * radius, size.z * height );
		}
		var bottom = centre - Vector3.Up * (size.z * .22f);
		var top = centre + new Vector3( size.x * .16f, 0, size.z );
		for ( int i = 0; i < sides; i++ )
		{
			Vector3 low = RingPoint( i, .65f, -.18f ), nextLow = RingPoint( i + 1, .65f, -.18f );
			Vector3 middle = RingPoint( i, 1, .18f ), nextMiddle = RingPoint( i + 1, 1, .18f );
			Vector3 high = RingPoint( i, .68f, .76f ), nextHigh = RingPoint( i + 1, .68f, .76f );
			int shade = i % 3 * 5 - 6;
			mesh.Face( bottom, nextLow, low, underside, shade );
			mesh.Quad( low, nextLow, nextMiddle, middle, edge, shade );
			mesh.Quad( middle, nextMiddle, nextHigh, high, sunlit, shade );
			mesh.Face( high, nextHigh, top, sunlit, 12 );
		}
	}

	public static Facets DistantIslands( WorldLook look, int seed )
	{
		var mesh = new Facets();
		var dice = new Dice( seed );
		for ( int bearing = 0; bearing < Bearings; bearing++ )
		{
			bool hasIsland = dice.ZeroToOne() < look.DistantIslandChance;
			var centre = DirectionOf( bearing ) * dice.Range( 19000, 27000 );
			if ( !hasIsland ) continue;
			if ( look.IsAboveClouds && bearing % 2 == 0 )
			{
				float radius = dice.Range( 700, 1500 );
				var top = centre.WithZ( look.Preset.KillZ + dice.Range( 500, 2300 ) );
				AddFloatingIsland( mesh, top, radius, dice.Range( .8f, 1.5f ) * radius, bearing );
			}
			else AddPeaks( mesh, dice, centre, look.IsAboveClouds ? look.Preset.KillZ - 500 : look.Preset.Water.Value - 40 );
		}
		return mesh;
	}

	static void AddPeaks( Facets mesh, Dice dice, Vector3 centre, float footHeight )
	{
		for ( int i = 0; i < 4; i++ )
		{
			var position = (centre + new Vector3( dice.Range( -1500, 1500 ), dice.Range( -1500, 1500 ), 0 )).WithZ( 0 );
			if ( position.Length < MinIslandDistance ) position = position.Normal * MinIslandDistance;
			mesh.Spike( position.WithZ( footHeight ), new Vector3( dice.Range( -200, 200 ), dice.Range( -200, 200 ), dice.Range( 700, 2300 ) ),
				Vector3.Forward * dice.Range( 950, 2000 ), Vector3.Left * dice.Range( 950, 2000 ),
				i % 2 == 0 ? new Color32( 104, 142, 160, 255 ) : new Color32( 122, 156, 166, 255 ), 7 );
		}
	}

	static void AddFloatingIsland( Facets mesh, Vector3 top, float radius, float depth, int seed )
	{
		const int sides = 9;
		Vector3 RingPoint( int i, float scale, float height )
		{
			var direction = new Vector3( MathF.Cos( i % sides * MathF.Tau / sides ), MathF.Sin( i % sides * MathF.Tau / sides ), 0 );
			return top + direction * (radius * scale * (.8f + .4f * Shape.ZeroToOne( i % sides, seed, 5 ))) + Vector3.Up * height;
		}
		for ( int i = 0; i < sides; i++ )
		{
			Vector3 rim = RingPoint( i, 1, 0 ), nextRim = RingPoint( i + 1, 1, 0 );
			Vector3 waist = RingPoint( i, .72f, -depth * .45f ), nextWaist = RingPoint( i + 1, .72f, -depth * .45f );
			int shade = i % 3 * 9 - 10;
			mesh.Face( top + Vector3.Up * (radius * .07f), rim, nextRim, new( 132, 172, 138, 255 ), shade );
			mesh.Quad( waist, nextWaist, nextRim, rim, new( 118, 146, 160, 255 ), shade );
			mesh.Face( top - Vector3.Up * depth, nextWaist, waist, new( 102, 132, 150, 255 ), shade );
		}
	}
}
