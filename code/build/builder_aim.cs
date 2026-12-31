namespace Overshoot;

public sealed partial class Builder
{
	readonly record struct RockHit( int Index, Vector3 Point, float Distance );

	Aim CastFromEye( Func<Piece, bool> filter = null )
	{
		var eye = Eye;
		return Aiming.Cast( course, eye.Position, eye.Forward, BuildView.Reach, filter );
	}

	Aim AimForPlacing( Func<Piece, bool> filter, bool useWorkPlane )
	{
		var eye = Eye;
		var aim = useWorkPlane && BuildView.Overhead && WorkHeight is float workHeight
			? Aiming.OnPlane( course, eye.Position, eye.Forward, BuildView.Reach, workHeight, filter )
			: CastFromEye( filter );
		if ( AimedRock() is not RockHit rock || aim.Hit && aim.Distance <= rock.Distance ) return aim;
		float groundHeight = course.Ground.Sample( rock.Point.x, rock.Point.y, out var normal );
		return Aim.OnGround( rock.Point.WithZ( groundHeight ), normal, eye.Position );
	}

	int? HoveredPieceId()
	{
		var aim = CastFromEye();
		bool rockInFront = AimedRock() is RockHit rock && (!aim.Hit || rock.Distance < aim.Distance);
		return rockInFront || aim.PieceId == 0 ? null : aim.PieceId;
	}

	RockHit? AimedRock()
	{
		var eye = Eye;
		var hit = Scene.Trace.Ray( eye.Position, eye.Position + eye.Forward * BuildView.Reach ).IgnoreGameObjectHierarchy( session.Local.GameObject ).Run();
		if ( !hit.Hit || !hit.GameObject.IsValid() ) return null;
		if ( hit.GameObject.Components.GetInAncestorsOrSelf<SceneryTag>()?.Index is not int index ) return null;
		return IsRemovableRock( index ) ? new( index, hit.EndPosition, hit.Distance ) : null;
	}

	bool IsRemovableRock( int index ) =>
		(uint)index < course.Preset.Scenery.Count && course.Preset.Scenery[index].Removable && !course.HiddenScenery.Contains( index );

	void RemoveAimed()
	{
		if ( AimedRock() is RockHit rock )
		{
			var aim = CastFromEye();
			bool rockInFront = aim.PieceId == 0 || rock.Distance < aim.Distance;
			if ( rockInFront )
			{
				if ( TrySubmit( new Change { HiddenScenery = new[] { rock.Index } } ) ) lessons.Practise( BuildLessons.ClearRock );
				return;
			}
		}
		if ( HoveredPieceId() is int hovered ) Remove( new[] { hovered } );
	}

	void Remove( IEnumerable<int> ids )
	{
		var change = Editing.Remove( course, ids );
		if ( change.Removed.Length > Change.MaxPieces ) session.Notify( "Too many pieces at once" );
		else if ( TrySubmit( change ) ) lessons.Practise( BuildLessons.Remove );
	}
}
