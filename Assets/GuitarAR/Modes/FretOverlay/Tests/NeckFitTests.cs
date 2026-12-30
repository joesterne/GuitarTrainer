using System;
using GuitarAR.Modes.FretOverlay;
using NUnit.Framework;
using UnityEngine;

namespace GuitarAR.Tests
{
    public class StickerCodeTests
    {
        static int Difference(int a, int b)
        {
            int n = 0;
            for (int x = a ^ b; x != 0; x &= x - 1) n++;
            return n;
        }

        [Test]
        public void NoStickerLooksLikeAnotherHoweverItIsTurnedOrMirrored()
        {
            for (int a = 0; a < StickerCode.Codes.Length; a++)
                for (int b = 0; b < StickerCode.Codes.Length; b++)
                {
                    ushort turned = StickerCode.Codes[b], mirrored = StickerCode.Mirror(turned);
                    for (int turn = 0; turn < 4; turn++)
                    {
                        if (a != b || turn > 0) Assert.GreaterOrEqual(Difference(StickerCode.Codes[a], turned), 6);
                        Assert.GreaterOrEqual(Difference(StickerCode.Codes[a], mirrored), 6);
                        turned = StickerCode.Turn(turned);
                        mirrored = StickerCode.Turn(mirrored);
                    }
                }
        }
    }

    public class NeckFitTests
    {
        static readonly Pose Neck = new Pose(new Vector3(-0.4f, 1.1f, 0.3f),
            Quaternion.LookRotation(new Vector3(1f, -0.2f, 0.1f), new Vector3(0f, 0.2f, 1f)));

        [Test]
        public void ThreeTouchesGiveTheNeck([Values(false, true)] bool leftHanded)
        {
            GuitarNeckShape shape = GuitarNeckShape.Standard;
            shape.LeftHanded = leftHanded;
            Vector3 At(float x, float z) => Neck.position + Neck.rotation * new Vector3(leftHanded ? -x : x, 0f, z);
            // The two real touches are both 6 mm too far along, and 8 mm too far apart.
            Pose fit = NeckFit.FromTouches(shape, At(0f, 0.002f), At(0f, shape.FretDistance(12) + 0.010f), At(-0.12f, 0.6f));
            Assert.Less(Quaternion.Angle(fit.rotation, Neck.rotation), 0.1f);
            Assert.AreEqual(0.006f, Vector3.Distance(fit.position, Neck.position), 1e-4f);
        }

        [Test]
        public void SwingKeepsTheNutAndMovesThe12thFret()
        {
            GuitarNeckShape shape = GuitarNeckShape.Standard;
            Pose moved = NeckFit.Swing(shape, Neck, 0.004f, -0.002f);
            Vector3 fret12 = new Vector3(0f, 0f, shape.FretDistance(12));
            Vector3 shift = Quaternion.Inverse(Neck.rotation) * (moved.rotation * fret12 - Neck.rotation * fret12);
            Assert.AreEqual(Neck.position, moved.position);
            Assert.AreEqual(0.004f, shift.x, 1e-4f);
            Assert.AreEqual(-0.002f, shift.y, 1e-4f);
        }

        [Test]
        public void AFingertipMustMoveAndThenStayPut()
        {
            var touch = new TouchDetector();
            touch.Begin();
            Vector3 rest = Vector3.zero, target = new Vector3(0.3f, 0f, 0f);
            for (int i = 0; i < 200; i++) Assert.IsFalse(touch.Add(rest, 0.014f, out _), "resting is not a touch");
            for (int i = 0; i < 20; i++) Assert.IsFalse(touch.Add(Vector3.Lerp(rest, target, i / 20f), 0.014f, out _));
            bool done = false;
            for (int i = 0; i < 80 && !done; i++)
            {
                done = touch.Add(target + Vector3.up * 0.001f * Mathf.Sin(i), 0.014f, out Vector3 at);
                if (done) Assert.Less(Vector3.Distance(at, target), 0.001f);
            }
            Assert.IsTrue(done);
        }
    }
}
