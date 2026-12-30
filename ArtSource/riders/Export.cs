using System.Globalization;
using System.IO;
using System.Text;
using Overshoot;

/// <summary>Writes every character's own meshes, and where the game's own pose code puts them, for riders.py.</summary>
public static class Export
{
	static string F( float v ) => v.ToString( "0.####", CultureInfo.InvariantCulture );
	static string P( Vector3 p ) => $"[{F( p.x )},{F( p.y )},{F( p.z )}]";

	static string Mesh( Facets f )
	{
		var text = new StringBuilder( "[" );
		for ( int i = 0; i < f.Vertices.Count; i += 3 )
		{
			var (a, b, c) = (f.Vertices[i], f.Vertices[i + 1], f.Vertices[i + 2]);
			if ( i > 0 ) text.Append( ',' );
			text.Append( $"[{P( a.Position )},{P( b.Position )},{P( c.Position )},[{a.Color.r},{a.Color.g},{a.Color.b}]]" );
		}
		return text.Append( ']' ).ToString();
	}

	/// <summary>The four columns of a transform, taken from the engine's own arithmetic.</summary>
	static string Matrix( params Transform[] chain )
	{
		var t = chain[0];
		for ( int i = 1; i < chain.Length; i++ ) t = t.ToWorld( chain[i] );
		var o = t.PointToWorld( Vector3.Zero );
		return $"[{P( t.PointToWorld( new Vector3( 1, 0, 0 ) ) - o )},{P( t.PointToWorld( new Vector3( 0, 1, 0 ) ) - o )},{P( t.PointToWorld( new Vector3( 0, 0, 1 ) ) - o )},{P( o )}]";
	}

	static string Pose( RiderLook look, Transform root, RiderPose p )
	{
		var parts = new List<string>
		{
			$"[\"Body\",{Matrix( root, p.Body )}]", $"[\"LeftArm\",{Matrix( root, p.Body, p.LeftArm )}]", $"[\"RightArm\",{Matrix( root, p.Body, p.RightArm )}]",
			$"[\"LeftLeg\",{Matrix( root, p.LeftLeg )}]", $"[\"RightLeg\",{Matrix( root, p.RightLeg )}]", $"[\"Pack\",{Matrix( root, p.Body, p.Pack )}]"
		};
		foreach ( var spot in look.Patches )
		{
			if ( !spot.OnArm )
			{
				parts.Add( $"[\"Patch\",{Matrix( root, p.Body, new Transform( spot.At, Rotation.FromYaw( spot.Yaw ) ) )}]" );
				continue;
			}
			foreach ( int side in new[] { 1, -1 } )
				parts.Add( $"[\"Patch\",{Matrix( root, p.Body, side > 0 ? p.LeftArm : p.RightArm, RiderPose.PatchOn( spot, side ) )}]" );
		}
		return "[" + string.Join( ",", parts ) + "]";
	}

	public static void Main( string[] args )
	{
		var text = new StringBuilder( "{\"buggy\":" + Mesh( BuggyArt.Whole() ) + ",\"riders\":[" );
		foreach ( var look in Riders.All )
		{
			if ( look != Riders.All[0] ) text.Append( ',' );
			var parts = Enum.GetValues<RiderPart>().Select( p => (p, f: RiderShapes.Make( look, p )) ).Where( p => p.f != null ).ToArray();
			int count = parts.Sum( p => p.f.Vertices.Count / 3 );
			float low = 0, high = 0;
			foreach ( var (part, f) in parts )
				foreach ( var v in f.Vertices )
				{
					if ( !v.Position.IsFinite || !v.Normal.IsFinite || v.Normal.Length < .9f ) Console.WriteLine( $"BAD {look.Key} {part} {v.Position} {v.Normal}" );
					if ( part is RiderPart.LeftLeg ) low = MathF.Min( low, v.Position.z + look.Hip.z );
					if ( part is RiderPart.Body or RiderPart.Pack ) high = MathF.Max( high, v.Position.z );
				}
			Console.WriteLine( $"{look.Key}: {count} triangles, sole {low}, top {high}" );
			var stand = new Transform( Vector3.Zero );
			var step = new RiderMotion { Walk = 1, Travel = 1, Phase = MathF.PI / 2 };
			Transform Seat( Vector3 seat ) => new( seat + look.Seat, Rotation.Identity, RiderPose.SeatScale );
			var poses = new (string Name, Transform Root, RiderPose Pose)[]
			{
				("stand", stand, RiderPose.Stand( look )), ("run", stand, RiderPose.Move( look, step )),
				("back", stand, RiderPose.Move( look, step with { Phase = -MathF.PI / 2 } )),
				("rise", stand, RiderPose.Move( look, new() { Air = 1, Fall = -.5f, Clock = .1f } )),
				("fall", stand, RiderPose.Move( look, new() { Air = 1, Fall = .8f } )),
				("duck", stand, RiderPose.Move( look, new() { Duck = 1 } )),
				("sneak", stand, RiderPose.Move( look, step with { Duck = 1 } )),
				("driver", Seat( new( 9, 0, 0 ) ), RiderPose.Sit( look, true )), ("passenger", Seat( new( -26, 0, 6 ) ), RiderPose.Sit( look, false ))
			};
			text.Append( $"{{\"key\":\"{look.Key}\",\"slot\":{Mesh( RiderShapes.Number( look.Id % 4 ) )},\"parts\":{{" );
			text.Append( string.Join( ",", parts.Select( p => $"\"{p.p}\":{Mesh( p.f )}" ) ) );
			text.Append( "},\"poses\":{" + string.Join( ",", poses.Select( p => $"\"{p.Name}\":{Pose( look, p.Root, p.Pose )}" ) ) + "}}" );
		}
		File.WriteAllText( args[0], text.Append( "]}" ).ToString() );
	}
}
