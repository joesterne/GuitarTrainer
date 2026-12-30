using System;
using UnityEngine;

namespace GuitarAR
{
    public enum Side { Left = 0, Right = 1 }

    public enum Finger { Thumb = 0, Index = 1, Middle = 2, Ring = 3, Little = 4 }

    /// <summary>The 26 OpenXR hand joints, in OpenXR order.</summary>
    public enum HandJoint
    {
        Palm = 0, Wrist = 1,
        ThumbMetacarpal = 2, ThumbProximal = 3, ThumbDistal = 4, ThumbTip = 5,
        IndexMetacarpal = 6, IndexProximal = 7, IndexIntermediate = 8, IndexDistal = 9, IndexTip = 10,
        MiddleMetacarpal = 11, MiddleProximal = 12, MiddleIntermediate = 13, MiddleDistal = 14, MiddleTip = 15,
        RingMetacarpal = 16, RingProximal = 17, RingIntermediate = 18, RingDistal = 19, RingTip = 20,
        LittleMetacarpal = 21, LittleProximal = 22, LittleIntermediate = 23, LittleDistal = 24, LittleTip = 25
    }

    public static class HandJoints
    {
        public const int Count = 26;
        public const int FingerCount = 5;

        /// <summary>The finger a joint belongs to, or null for the palm and wrist.</summary>
        public static Finger? FingerOf(int joint)
        {
            if (joint < 2) return null;
            return joint < 6 ? Finger.Thumb : (Finger)(1 + (joint - 6) / 5);
        }

        public static HandJoint Tip(Finger finger) =>
            finger == Finger.Thumb ? HandJoint.ThumbTip : (HandJoint)(10 + ((int)finger - 1) * 5);
    }

    /// <summary>
    /// One hand at one moment, in world space and metres. Modes should read these rather than
    /// Meta SDK types, so recordings, remote players and tests can supply hands as well.
    /// </summary>
    [Serializable]
    public sealed class HandFrame
    {
        public Side Side;

        /// <summary>Time.unscaledTimeAsDouble when the frame was read.</summary>
        public double Time;

        /// <summary>False when the headset has no pose for the hand. Joints then hold the last known pose.</summary>
        public bool IsTracked;

        /// <summary>The headset's own confidence in the whole hand.</summary>
        public bool IsHighConfidence;

        public readonly Pose[] Joints = new Pose[HandJoints.Count];
        public readonly bool[] FingerHighConfidence = new bool[HandJoints.FingerCount];

        public Pose this[HandJoint joint] => Joints[(int)joint];

        public Pose Tip(Finger finger) => Joints[(int)HandJoints.Tip(finger)];

        public HandFrame(Side side)
        {
            Side = side;
            for (int i = 0; i < Joints.Length; i++) Joints[i] = Pose.identity;
        }

        public void CopyFrom(HandFrame other)
        {
            Side = other.Side;
            Time = other.Time;
            IsTracked = other.IsTracked;
            IsHighConfidence = other.IsHighConfidence;
            Array.Copy(other.Joints, Joints, Joints.Length);
            Array.Copy(other.FingerHighConfidence, FingerHighConfidence, FingerHighConfidence.Length);
        }
    }

    /// <summary>Supplies raw hands: the headset, a demo, a recording or a remote player.</summary>
    public interface IHandPoseSource
    {
        /// <summary>True when this source can supply hands on this device right now.</summary>
        bool IsAvailable { get; }

        /// <summary>Fills in the latest raw pose. Leave the joints alone when the hand is not tracked.</summary>
        void Read(HandFrame into);
    }
}
