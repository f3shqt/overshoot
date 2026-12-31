namespace Overshoot;

internal readonly record struct RockHit( int Index, Vector3 Point, float Distance );

internal sealed class BuilderEye( Workbench bench )
{
	const float MinLevelLook = .2f;

	public CameraComponent Camera => bench.Session.IsValid() ? bench.Session.Camera : null;
	public Ray Ray => View.Aim( Camera );
	public float Reach => View.Reach;
	public bool AcceptsClicks => View.AcceptsClicks;
	public bool Clicked => AcceptsClicks && Input.Pressed( "Attack1" );
	public float? WorkHeight { get; set; }

	IBuildView View => bench.Session.View;
	Course Course => bench.Course;

	public Vector3 LevelLook
	{
		get
		{
			if ( !Camera.IsValid() ) return Vector3.Forward;
			var rotation = Camera.WorldRotation;
			bool looksStraightDown = rotation.Forward.WithZ( 0 ).Length <= MinLevelLook;
			return looksStraightDown ? rotation.Up : rotation.Forward;
		}
	}

	public Aim Cast( Func<Piece, bool> filter = null )
	{
		var ray = Ray;
		return Aiming.Cast( Course, ray.Position, ray.Forward, Reach, filter );
	}

	public Aim CastForPlacing( Func<Piece, bool> filter, bool useWorkPlane )
	{
		var ray = Ray;
		var aim = useWorkPlane && View.Overhead && WorkHeight is float workHeight
			? Aiming.OnPlane( Course, ray.Position, ray.Forward, Reach, workHeight, filter )
			: Cast( filter );
		if ( AimedRock() is not RockHit rock || aim.Hit && aim.Distance <= rock.Distance ) return aim;
		float groundHeight = Course.Ground.Sample( rock.Point.x, rock.Point.y, out var normal );
		return Aim.OnGround( rock.Point.WithZ( groundHeight ), normal, ray.Position );
	}

	public int? HoveredPieceId()
	{
		var aim = Cast();
		bool rockInFront = AimedRock() is RockHit rock && (!aim.Hit || rock.Distance < aim.Distance);
		return rockInFront || aim.PieceId == 0 ? null : aim.PieceId;
	}

	public RockHit? AimedRock()
	{
		var ray = Ray;
		var hit = bench.Session.Scene.Trace.Ray( ray.Position, ray.Position + ray.Forward * Reach )
			.IgnoreGameObjectHierarchy( bench.Session.Local.GameObject ).Run();
		if ( !hit.Hit || !hit.GameObject.IsValid() ) return null;
		if ( hit.GameObject.Components.GetInAncestorsOrSelf<SceneryTag>()?.Index is not int index ) return null;
		return IsRemovableRock( index ) ? new( index, hit.EndPosition, hit.Distance ) : null;
	}

	bool IsRemovableRock( int index ) =>
		(uint)index < Course.Preset.Scenery.Count && Course.Preset.Scenery[index].Removable && !Course.HiddenScenery.Contains( index );
}
