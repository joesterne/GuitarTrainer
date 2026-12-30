using System.Collections.Generic;
using UnityEngine;

namespace GuitarAR.MetaXR
{
    /// <summary>Reads hands from the Meta XR Core SDK (OVRHand and OVRSkeleton, OpenXR joints).</summary>
    public sealed class MetaHandPoseSource : MonoBehaviour, IHandPoseSource, IHandTrackingOptions
    {
        [SerializeField] OVRHand leftHand;
        [SerializeField] OVRHand rightHand;
        [SerializeField] OVRSkeleton leftSkeleton;
        [SerializeField] OVRSkeleton rightSkeleton;

        bool _fastMotion;
        bool _warned;

        public bool IsAvailable => isActiveAndEnabled && OVRManager.isHmdPresent;

        public bool FastMotion
        {
            get => _fastMotion;
            set
            {
                // Meta offers no way to read the mode back, so this remembers what was last asked for.
                OVRPlugin.Result result = OVRPlugin.RequestFastMotionMode(value);
                if (result == OVRPlugin.Result.Success) _fastMotion = value;
                else Debug.LogWarning($"The headset refused Fast Motion Mode = {value}: {result}");
            }
        }

        public void Read(HandFrame into)
        {
            bool left = into.Side == Side.Left;
            OVRHand hand = left ? leftHand : rightHand;
            OVRSkeleton skeleton = left ? leftSkeleton : rightSkeleton;

            IList<OVRBone> bones = skeleton.Bones;
            bool usable = hand.IsDataValid && hand.IsTracked && skeleton.IsInitialized && skeleton.IsDataValid;
            if (usable && (!skeleton.GetSkeletonType().IsOpenXRHandSkeleton() || bones.Count < HandJoints.Count))
            {
                if (!_warned) Debug.LogError("Guitar AR needs Hand Skeleton Version set to OpenXR on OVRManager.", this);
                _warned = true;
                usable = false;
            }

            into.IsTracked = usable;
            into.IsHighConfidence = usable && hand.IsDataHighConfidence;
            for (int f = 0; f < HandJoints.FingerCount; f++)
                into.FingerHighConfidence[f] = usable &&
                    hand.GetFingerConfidence((OVRHand.HandFinger)f) == OVRHand.TrackingConfidence.High;
            if (!usable) return;

            for (int i = 0; i < HandJoints.Count; i++)
            {
                Transform bone = bones[i].Transform;
                into.Joints[i] = new Pose(bone.position, bone.rotation);
            }
        }
    }
}
