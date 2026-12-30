using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;

namespace GuitarAR.Tests
{
    public class HandFrameFilterTests
    {
        static HandFrame Frame(double time, Vector3 wrist, Vector3 fingerOffset, bool sure = true)
        {
            var f = new HandFrame(Side.Left) { Time = time, IsTracked = true, IsHighConfidence = true };
            for (int i = 0; i < HandJoints.Count; i++) f.Joints[i] = new Pose(wrist + fingerOffset, Quaternion.identity);
            f.Joints[(int)HandJoint.Wrist] = new Pose(wrist, Quaternion.identity);
            for (int i = 0; i < 5; i++) f.FingerHighConfidence[i] = sure;
            return f;
        }

        static float Shake(bool sure)
        {
            var random = new System.Random(1);
            var filter = new HandFrameFilter();
            var result = new HandFrame(Side.Left);
            double sum = 0;
            int n = 0;
            for (int i = 0; i < 600; i++)
            {
                float noise = ((float)random.NextDouble() - 0.5f) * 0.004f;
                filter.Apply(Frame(i / 72.0, Vector3.zero, new Vector3(noise, 0f, 0.1f), sure), result);
                if (i < 100) continue;
                sum += result.Tip(Finger.Index).position.x * result.Tip(Finger.Index).position.x;
                n++;
            }
            return Mathf.Sqrt((float)(sum / n));
        }

        [Test]
        public void SteadiesAStillHandAndMoreSoWhenUnsure()
        {
            const float rawShake = 0.004f / 3.464f; // RMS of uniform noise
            Assert.Less(Shake(true), rawShake * 0.6f);
            Assert.Less(Shake(false), Shake(true));
        }

        [Test]
        public void KeepsUpWithAStrum()
        {
            var filter = new HandFrameFilter();
            var result = new HandFrame(Side.Right);
            float worst = 0f;
            for (int i = 0; i < 288; i++)
            {
                double t = i / 72.0;
                float y = 0.1f * Mathf.Sin((float)t * 2f * Mathf.PI * 3f);
                filter.Apply(Frame(t, new Vector3(0f, y, 0f), Vector3.forward * 0.1f), result);
                if (i > 72) worst = Mathf.Max(worst, Mathf.Abs(result[HandJoint.Wrist].position.y - y));
            }
            Assert.Less(worst, 0.015f, "20 cm strum, three times a second");
        }

        [Test]
        public void HoldsTheLastPoseWhenTheHandIsLost()
        {
            var filter = new HandFrameFilter();
            var result = new HandFrame(Side.Left);
            filter.Apply(Frame(0, Vector3.one, Vector3.forward), result);
            filter.Apply(new HandFrame(Side.Left) { Time = 0.1 }, result);
            Assert.IsFalse(result.IsTracked);
            Assert.AreEqual(Vector3.one, result[HandJoint.Wrist].position);
        }

        [Test]
        public void JumpsStraightToAHandThatComesBack()
        {
            var filter = new HandFrameFilter();
            var result = new HandFrame(Side.Left);
            filter.Apply(Frame(0, Vector3.zero, Vector3.forward), result);
            filter.Apply(Frame(1, Vector3.one * 5f, Vector3.forward), result);
            Assert.AreEqual(Vector3.one * 5f, result[HandJoint.Wrist].position);
        }
    }

    public class TrackingQualityTests
    {
        [Test]
        public void CountsDropoutsAndConfidence()
        {
            var q = new TrackingQuality();
            var f = new HandFrame(Side.Left);
            for (int i = 0; i < 10; i++)
            {
                f.Time = i * 0.1;
                f.IsTracked = i < 4 || i > 6;
                f.IsHighConfidence = i < 4;
                f.FingerHighConfidence[(int)Finger.Ring] = i < 2;
                q.Add(f);
            }
            Assert.AreEqual(0.7f, q.TrackedShare, 1e-4f);
            Assert.AreEqual(0.4f, q.HighConfidenceShare, 1e-4f);
            Assert.AreEqual(0.2f, q.FingerShare(Finger.Ring), 1e-4f);
            Assert.AreEqual(1, q.Dropouts);
            Assert.AreEqual(0.3f, q.LongestDropout, 1e-4f);
            Assert.AreEqual(TrackingQuality.CsvHeader.Split(',').Length, q.ToCsv().Split(',').Length);
        }

        [Test]
        public void HandHiddenFromTheStartIsNotADropout()
        {
            var q = new TrackingQuality();
            for (int i = 0; i < 5; i++) q.Add(new HandFrame(Side.Left) { Time = i });
            Assert.AreEqual(0, q.Dropouts);
            Assert.AreEqual(0f, q.LongestDropout);
        }
    }

    public class GuitarNeckTests
    {
        [Test]
        public void FretsFollowEqualTemperament()
        {
            var neck = GuitarNeckShape.Standard;
            Assert.AreEqual(0f, neck.FretDistance(0), 1e-6f);
            Assert.AreEqual(neck.ScaleLength / 2f, neck.FretDistance(12), 1e-5f);
        }

        [Test]
        public void ThinStringIsNearestTheFloorForARightHandedPlayer()
        {
            // Neck to the player's left, so nut to bridge runs right, and the fretboard faces away.
            var neck = new GuitarNeck();
            neck.Publish(new Pose(new Vector3(0f, 1f, 0f), Quaternion.LookRotation(Vector3.right, Vector3.forward)));
            Assert.Less(neck.NoteWorldPosition(1, 5).y, neck.NoteWorldPosition(6, 5).y);
        }
    }

    public class ModeHostTests
    {
        class TestMode : PracticeMode
        {
            public static readonly List<string> Log = new List<string>();
            public bool Throws;
            protected override void OnEnter()
            {
                if (Throws) throw new System.InvalidOperationException("broken mode");
                Log.Add("enter " + name);
            }
            protected override void OnExit() => Log.Add("exit " + name);
        }

        readonly List<GameObject> _objects = new List<GameObject>();

        TestMode Prefab(string name, bool exclusive)
        {
            var go = new GameObject(name);
            _objects.Add(go);
            var mode = go.AddComponent<TestMode>();
            var so = new UnityEditor.SerializedObject(mode);
            so.FindProperty("displayName").stringValue = name;
            so.FindProperty("exclusive").boolValue = exclusive;
            so.ApplyModifiedPropertiesWithoutUndo();
            return mode;
        }

        ModeHost Host()
        {
            var go = new GameObject("host");
            _objects.Add(go);
            return go.AddComponent<ModeHost>();
        }

        [TearDown]
        public void Clean()
        {
            foreach (var o in _objects) Object.DestroyImmediate(o);
            _objects.Clear();
            TestMode.Log.Clear();
        }

        [Test]
        public void ExclusiveModesReplaceEachOtherAndToolsStay()
        {
            var host = Host();
            TestMode lesson = Prefab("lesson", true), jam = Prefab("jam", true), tuner = Prefab("tuner", false);
            host.Start(tuner);
            host.Start(lesson);
            host.Start(jam);
            Assert.IsTrue(host.IsRunning(tuner));
            Assert.IsFalse(host.IsRunning(lesson));
            Assert.IsTrue(host.IsRunning(jam));
        }

        [Test]
        public void ABrokenModeIsRemovedAndTheRestKeepRunning()
        {
            var host = Host();
            TestMode good = Prefab("good", false), bad = Prefab("bad", false);
            bad.Throws = true;
            host.Start(good);
            UnityEngine.TestTools.LogAssert.Expect(LogType.Exception, "InvalidOperationException: broken mode");
            host.Start(bad);
            Assert.IsFalse(host.IsRunning(bad));
            Assert.IsTrue(host.IsRunning(good));
        }
    }
}
