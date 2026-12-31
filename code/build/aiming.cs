namespace Overshoot;

/// <summary>What a ray rests on. PieceId is 0 and Face is null on the ground and on the overhead work plane.</summary>
public readonly record struct Aim( bool Hit, Vector3 Point, Vector3 Normal, int PieceId, HullFace Face, float Distance, Vector3 Eye )
{
	public bool OnWorkPlane { get; init; }

	public static Aim OnGround( Vector3 point, Vector3 normal, Vector3 eye, float distance = 0 ) => new( true, point, normal, 0, null, distance, eye );
}

public static class Aiming
{
	const float DeepestAim = Ground.MinHeight - 900;
	const float MinDescent = .01f, MinWorkPlaneSlope = .001f, MinApproachSpeed = 1e-6f;
	const float PieceSearchStride = 400, PieceSearchMargin = 1;
	const float GroundSearchStride = 20;
	const int CrossingRefinements = 14;
	const float InsideSearchRadius = .5f, MinInsideDepth = .1f;

	readonly record struct HullEntry( float Distance, HullFace Face );
	readonly record struct PieceHit( Piece Piece, HullEntry Entry );

	public static Aim Cast( Course course, Vector3 from, Vector3 look, float reach, Func<Piece, bool> filter = null )
	{
		look = look.Normal;
		reach = ReachDownToDeepestAim( from, look, reach );
		var pieceHit = FindPiece( course, from, look, reach, filter );
		if ( FindGround( course.Ground, from, look, pieceHit?.Entry.Distance ?? reach ) is float groundDistance )
		{
			var ground = from + look * groundDistance;
			ground.z = course.Ground.Sample( ground.x, ground.y, out var normal );
			return Aim.OnGround( ground, normal, from, groundDistance );
		}
		if ( pieceHit is not PieceHit hit ) return default;
		var (distance, face) = hit.Entry;
		return new Aim( true, from + look * distance, hit.Piece.Rotation * face.Normal, hit.Piece.Id, face, distance, from );
	}

	public static Aim OnPlane( Course course, Vector3 from, Vector3 look, float reach, float height, Func<Piece, bool> filter = null )
	{
		look = look.Normal;
		var aim = Cast( course, from, look, reach, filter );
		if ( MathF.Abs( look.z ) < MinWorkPlaneSlope ) return aim;
		float planeDistance = (height - from.z) / look.z;
		bool planeInReach = planeDistance > 0 && planeDistance <= reach;
		bool pieceInFront = aim.PieceId != 0 && aim.Distance <= planeDistance;
		if ( !planeInReach || pieceInFront ) return aim;
		return Aim.OnGround( (from + look * planeDistance).WithZ( height ), Vector3.Up, from, planeDistance ) with { OnWorkPlane = true };
	}

	public static bool IsInsidePiece( Course course, Vector3 point, Func<Piece, bool> filter )
	{
		foreach ( var piece in course.Near( point, InsideSearchRadius ) )
		{
			if ( !filter( piece ) ) continue;
			var local = piece.Rotation.Inverse * (point - piece.Position);
			if ( HullFace.ByHull( piece.Kind ).Any( hull => hull.All( face => Vector3.Dot( face.Normal, local ) < face.Offset - MinInsideDepth ) ) ) return true;
		}
		return false;
	}

	static float ReachDownToDeepestAim( Vector3 from, Vector3 look, float reach ) =>
		look.z < -MinDescent ? MathF.Min( reach, MathF.Max( 0, (from.z - DeepestAim) / -look.z ) ) : reach;

	static PieceHit? FindPiece( Course course, Vector3 from, Vector3 look, float reach, Func<Piece, bool> filter )
	{
		PieceHit? nearest = null;
		float nearestDistance = reach;
		for ( float searched = 0; searched < reach && searched < nearestDistance; searched += PieceSearchStride )
		{
			var start = from + look * searched;
			var end = from + look * MathF.Min( reach, searched + PieceSearchStride );
			var area = new BBox( Vector3.Min( start, end ) - PieceSearchMargin, Vector3.Max( start, end ) + PieceSearchMargin );
			foreach ( var piece in course.Near( area ) )
			{
				if ( filter != null && !filter( piece ) ) continue;
				if ( EnterPiece( piece, from, look, nearestDistance ) is not HullEntry entry ) continue;
				nearest = new( piece, entry );
				nearestDistance = entry.Distance;
			}
		}
		return nearest;
	}

	static HullEntry? EnterPiece( Piece piece, Vector3 from, Vector3 look, float reach )
	{
		var toLocal = piece.Rotation.Inverse;
		var localFrom = toLocal * (from - piece.Position);
		var localLook = toLocal * look;
		HullEntry? nearest = null;
		foreach ( var hull in HullFace.ByHull( piece.Kind ) )
			if ( EnterHullFromOutside( hull, localFrom, localLook ) is HullEntry entry && entry.Distance < (nearest?.Distance ?? reach) ) nearest = entry;
		return nearest;
	}

	static HullEntry? EnterHullFromOutside( HullFace[] hull, Vector3 from, Vector3 look )
	{
		float entry = float.MinValue, exit = float.MaxValue;
		HullFace entryFace = null;
		foreach ( var face in hull )
		{
			float gap = Vector3.Dot( face.Normal, from ) - face.Offset, separationSpeed = Vector3.Dot( face.Normal, look );
			if ( MathF.Abs( separationSpeed ) < MinApproachSpeed )
			{
				if ( gap <= 0 ) continue;
				return null;
			}
			float crossing = -gap / separationSpeed;
			if ( separationSpeed > 0 ) exit = MathF.Min( exit, crossing );
			else if ( crossing > entry )
			{
				entry = crossing;
				entryFace = face;
			}
		}
		bool missed = entry > exit, startedInside = entry < 0;
		return missed || startedInside || entryFace == null ? null : new( entry, entryFace );
	}

	static float? FindGround( Ground ground, Vector3 from, Vector3 look, float reach )
	{
		float HeightAbove( float distance )
		{
			var point = from + look * distance;
			return point.z - ground.HeightAt( point );
		}

		float previous = look.z < -MinDescent ? Math.Clamp( (from.z - Ground.MaxHeight - 1) / -look.z, 0, reach ) : 0;
		float previousHeight = HeightAbove( previous );
		for ( float distance = MathF.Min( previous + GroundSearchStride, reach ); ; distance = MathF.Min( distance + GroundSearchStride, reach ) )
		{
			float height = HeightAbove( distance );
			bool crossesDownward = previousHeight >= 0 && height < 0;
			if ( crossesDownward )
			{
				var (above, below) = NarrowCrossing( HeightAbove, previous, distance );
				if ( ground.IsSolid( from + look * below ) ) return above;
			}
			if ( distance >= reach ) return null;
			previousHeight = height;
			previous = distance;
		}
	}

	static (float Above, float Below) NarrowCrossing( Func<float, float> heightAbove, float above, float below )
	{
		for ( int i = 0; i < CrossingRefinements; i++ )
		{
			float middle = (above + below) / 2;
			if ( heightAbove( middle ) >= 0 ) above = middle;
			else below = middle;
		}
		return (above, below);
	}
}
