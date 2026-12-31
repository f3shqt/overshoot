namespace Overshoot;

/// <summary>The standard s&box arm holding the remote, to match the standard body. The arm comes without a grip of its
/// own, so its fingers are bent here. Places are in the remote's own space.</summary>
public static class RemoteHand
{
	const string ArmsModel = "weapons/shared/first_person/v_first_person_arms_human.vmdl";
	const string Wrist = "hand_R", OtherArm = "_L";
	const float Size = 1.05f, WristToPalm = 2.2f, AcrossDegrees = 35;
	static readonly Vector3 palm = new( -1.7f, 0, -1.5f );

	readonly record struct Joint( string Bone, string Parent, Angles Bend );

	static readonly Joint[] joints = Finger( "index", 45, 60, 40 ).Concat( Finger( "middle", 48, 62, 40 ) )
		.Concat( Finger( "ring", 50, 62, 40 ) ).Concat( Finger( "pinky", 52, 60, 40 ) ).Concat( Thumb() ).ToArray();

	static Joint[] Finger( string name, float knuckle, float middle, float tip ) => new Joint[]
	{
		new( $"finger_{name}_meta_R", Wrist, default ),
		new( $"finger_{name}_0_R", $"finger_{name}_meta_R", new( knuckle, 0, 0 ) ),
		new( $"finger_{name}_1_R", $"finger_{name}_0_R", new( middle, 0, 0 ) ),
		new( $"finger_{name}_2_R", $"finger_{name}_1_R", new( tip, 0, 0 ) )
	};

	/// <summary>Over the edge and onto the switch.</summary>
	static Joint[] Thumb() => new Joint[]
	{
		new( "finger_thumb_0_R", Wrist, new( -4, 39, -34 ) ),
		new( "finger_thumb_1_R", "finger_thumb_0_R", new( 39, 0, 0 ) ),
		new( "finger_thumb_2_R", "finger_thumb_1_R", new( 20, 0, 0 ) )
	};

	public static SkinnedModelRenderer Create( GameObject remote )
	{
		var arm = Kit.Child( remote, "Hand", Vector3.Zero, Rotation.Identity ).AddComponent<SkinnedModelRenderer>();
		arm.Model = Model.Load( ArmsModel );
		arm.UseAnimGraph = false;
		arm.RenderType = ModelRenderer.ShadowRenderType.Off;
		var resting = Resting( arm, Wrist );
		var fingers = Rotation.FromYaw( AcrossDegrees ).Forward;
		var turn = Rotation.LookAt( fingers, Vector3.Down ) * resting.Rotation.Inverse;
		arm.LocalTransform = new Transform( palm - fingers * (WristToPalm * Size) - turn * (resting.Position * Size), turn, Size );
		return arm;
	}

	/// <summary>Close the hand. The engine forgets this whenever the arm is switched off.</summary>
	public static void Grip( SkinnedModelRenderer arm )
	{
		if ( arm.SceneModel is not { } drawn ) return;
		var bent = new Dictionary<string, Transform> { [Wrist] = Resting( arm, Wrist ) };
		foreach ( var joint in joints )
		{
			var local = Resting( arm, joint.Parent ).ToLocal( Resting( arm, joint.Bone ) );
			local.Rotation *= joint.Bend.ToRotation();
			bent[joint.Bone] = bent[joint.Parent].ToWorld( local );
		}
		var hidden = new Transform( bent[Wrist].Position, Rotation.Identity, .0001f );
		for ( int i = 0; i < arm.Model.BoneCount; i++ )
		{
			var name = arm.Model.GetBoneName( i );
			if ( bent.TryGetValue( name, out var place ) ) drawn.SetBoneOverride( i, place );
			else if ( name.Contains( OtherArm ) ) drawn.SetBoneOverride( i, hidden );
		}
	}

	static Transform Resting( SkinnedModelRenderer arm, string bone ) => arm.Model.GetBoneTransform( bone ).WithScale( 1 );
}
