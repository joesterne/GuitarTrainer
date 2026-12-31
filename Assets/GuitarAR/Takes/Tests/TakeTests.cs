using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using UnityEngine;
using Object = UnityEngine.Object;

namespace GuitarAR.Takes.Tests
{
    public class TakeTests
    {
        const int Rate = 48000;
        static readonly DateTime When = new DateTime(2026, 12, 31, 15, 4, 22, DateTimeKind.Local);
        string _folder;

        [SetUp]
        public void UseAnotherFolder()
        {
            _folder = Path.Combine(Path.GetTempPath(), "guitar-ar-takes-" + Guid.NewGuid().ToString("N"));
            TakeLibrary.Folder = _folder;
        }

        [TearDown]
        public void PutBack()
        {
            TakeLibrary.Folder = null;
            if (Directory.Exists(_folder)) Directory.Delete(_folder, true);
        }

        static HandFrame[] Demo(double time)
        {
            var hands = new[] { new HandFrame(Side.Left), new HandFrame(Side.Right) };
            foreach (HandFrame hand in hands)
            {
                hand.Time = time;
                new DemoHands().Read(hand);
            }
            return hands;
        }

        static HandTrack DemoTrack(double seconds, double rate = 72)
        {
            var track = new HandTrack();
            for (int i = 0; i <= seconds * rate; i++)
            {
                HandFrame[] hands = Demo(i / rate);
                track.Add(hands[0], hands[1], i / rate);
            }
            return track;
        }

        static void AssertSame(HandFrame expected, HandFrame actual, float metres, float degrees)
        {
            for (int i = 0; i < HandJoints.Count; i++)
            {
                Assert.Less(Vector3.Distance(expected.Joints[i].position, actual.Joints[i].position), metres, ((HandJoint)i).ToString());
                Assert.Less(Quaternion.Angle(expected.Joints[i].rotation, actual.Joints[i].rotation), degrees, ((HandJoint)i).ToString());
            }
        }

        [Test]
        public void HandsComeBackAsTheyWere()
        {
            HandTrack track = DemoTrack(20);           // More than one block of frames.
            Assert.AreEqual(1441, track.Count);
            foreach (double time in new[] { 0.0, 3.3, 7.1111, 19.99 })
                foreach (HandFrame expected in Demo(time))
                {
                    var actual = new HandFrame(expected.Side);
                    track.Read(expected.Side, time, Pose.identity, actual);
                    Assert.IsTrue(actual.IsTracked && actual.IsHighConfidence && actual.FingerHighConfidence.All(f => f));
                    AssertSame(expected, actual, 0.0005f, 0.5f);
                }
        }

        [Test]
        public void HandsMoveToWhereThePlayerSitsNow()
        {
            HandTrack track = DemoTrack(1);
            track.Home = new Pose(new Vector3(0.1f, 1f, 0.3f), Quaternion.Euler(0, 30, 0));
            var now = new Pose(new Vector3(-2f, 0.8f, 4f), Quaternion.Euler(0, 210, 0));
            HandFrame before = Demo(0.5)[0], after = new HandFrame(Side.Left);
            track.Read(Side.Left, 0.5, now, after);
            for (int i = 0; i < HandJoints.Count; i++)
            {
                Vector3 was = Quaternion.Inverse(track.Home.rotation) * (before.Joints[i].position - track.Home.position);
                Vector3 now2 = Quaternion.Inverse(now.rotation) * (after.Joints[i].position - now.position);
                Assert.Less(Vector3.Distance(was, now2), 0.0005f);
            }
        }

        [Test]
        public void ALostHandStaysLostUntilItIsSeenAgain()
        {
            var track = new HandTrack();
            for (int i = 0; i < 100; i++)
            {
                HandFrame[] hands = Demo(i / 50.0);
                hands[0].IsTracked = i < 20 || i >= 60;
                hands[1].FingerHighConfidence[(int)Finger.Ring] = false;
                track.Add(hands[0], hands[1], i / 50.0);
            }
            var hand = new HandFrame(Side.Left);
            track.Read(Side.Left, 0.3, Pose.identity, hand);
            Assert.IsTrue(hand.IsTracked);
            track.Read(Side.Left, 0.8, Pose.identity, hand);
            Assert.IsFalse(hand.IsTracked);
            track.Read(Side.Left, 1.3, Pose.identity, hand);
            Assert.IsTrue(hand.IsTracked);
            track.Read(Side.Right, 0.8, Pose.identity, hand);
            Assert.IsTrue(hand.IsTracked);
            Assert.IsFalse(hand.FingerHighConfidence[(int)Finger.Ring]);
            Assert.IsTrue(hand.FingerHighConfidence[(int)Finger.Index]);
        }

        /// <summary>
        /// A player whose hand jumps up at the moment each note sounds. Sound reaches the app late and in
        /// uneven lumps, and hand frames have a clock of their own, as on the headset.
        /// </summary>
        static TakeRecorder Perform(double[] notes, double seconds, float noise = 0.0005f, float delay = 0f, double lostAt = -1)
        {
            const double pressedAt = 1000.0, handClock = 640.0;
            var recorder = new TakeRecorder();
            var random = new System.Random(3);
            double heardUntil = pressedAt;
            for (int frame = 0; frame / 72.0 < seconds && recorder.Now != TakeRecorder.Step.Finished; frame++)
            {
                double now = pressedAt + frame / 72.0;
                HandFrame[] hands = Demo(0);
                double sinceNote = notes.Select(n => now - pressedAt - n).Where(s => s >= 0).DefaultIfEmpty(9).Min();
                foreach (HandFrame hand in hands)
                {
                    hand.Time = now - handClock;
                    for (int i = 0; i < HandJoints.Count; i++) hand.Joints[i].position += Vector3.up * (sinceNote < 0.2 ? 0.1f : 0f);
                }
                recorder.AddHands(hands[0], hands[1], now + random.NextDouble() * 0.004);

                if (random.NextDouble() < 0.4) continue;
                if (lostAt > 0 && now - pressedAt > lostAt && now - pressedAt < lostAt + 3) { heardUntil = now; continue; }
                var samples = new float[(int)((now - heardUntil) * Rate)];
                for (int i = 0; i < samples.Length; i++)
                {
                    double t = heardUntil - pressedAt + (double)i / Rate - delay;
                    samples[i] = noise * ((float)random.NextDouble() * 2 - 1);
                    foreach (double note in notes)
                        if (t >= note && t < note + 1) samples[i] += (float)(0.1 * Math.Sin((t - note) * 1400) * Math.Exp(-(t - note) * 5));
                }
                heardUntil += (double)samples.Length / Rate;
                recorder.AddSound(samples, Rate, now);
            }
            return recorder;
        }

        static double FirstLoudSecond(Take take, double after = 0)
        {
            for (int i = (int)(after * Rate); i < take.Samples.Length; i++) if (Math.Abs((int)take.Samples[i]) > 600) return (double)i / Rate;
            return -1;
        }

        static double FirstJump(Take take, double after = 0)
        {
            var hand = new HandFrame(Side.Right);
            take.ReadHand(Side.Right, after, take.Hands.Home, hand);
            float rest = hand[HandJoint.Wrist].position.y;
            for (double t = after; t < take.Seconds; t += 0.001)
            {
                take.ReadHand(Side.Right, t, take.Hands.Home, hand);
                if (hand[HandJoint.Wrist].position.y > rest + 0.05f) return t;
            }
            return -1;
        }

        [Test]
        public void EndsByItselfAndCutsOffTheWaiting()
        {
            TakeRecorder recorder = Perform(new[] { 1.0, 5.0, 7.0, 9.0 }, 60);
            Assert.AreEqual(TakeRecorder.Step.Finished, recorder.Now);
            Assert.IsTrue(recorder.GuitarHeard);
            Take take = recorder.Finish(Pose.identity, 0f, When);
            // From half a second before the note at 5 s until the last one has died away. The one at 1 s was during the count-in.
            Assert.AreEqual(0.5, FirstLoudSecond(take), 0.02);
            Assert.That(take.Seconds, Is.InRange(5.0, 6.6));
            Assert.AreEqual(take.Seconds, take.Info.seconds, 0.001);
            Assert.AreEqual(When, take.Info.RecordedAt);
        }

        [Test]
        public void HandsAndSoundStayTogether()
        {
            const float delay = 0.12f;
            Take take = Perform(new[] { 4.0, 6.0, 11.0 }, 60, delay: delay).Finish(Pose.identity, delay, When);
            foreach (double after in new[] { 0.0, 1.5, 6.5 })
                Assert.AreEqual(FirstLoudSecond(take, after), FirstJump(take, after), 0.02, $"after {after} s");
        }

        [Test]
        public void HandsAndSoundStayTogetherWhenSoundWasLost()
        {
            Take take = Perform(new[] { 4.0, 5.0, 10.0 }, 60, lostAt: 6).Finish(Pose.identity, 0f, When);
            Assert.AreEqual(6.5, FirstLoudSecond(take, 3), 0.05);
            Assert.AreEqual(FirstLoudSecond(take, 3), FirstJump(take, 3), 0.03);
        }

        [Test]
        public void KeepsEverythingWhenNoGuitarIsHeard()
        {
            TakeRecorder recorder = Perform(new double[0], 12);
            Assert.AreEqual(TakeRecorder.Step.Recording, recorder.Now, "silence alone must not end it before the first note");
            Take take = recorder.Finish(Pose.identity, 0f, When);
            Assert.IsFalse(take.Info.guitarHeard);
            Assert.AreEqual(9, take.Seconds, 0.1);
        }

        [Test]
        public void StoppingDuringTheCountInMakesNoTake()
        {
            Assert.IsNull(new TakeRecorder().Finish(Pose.identity, 0f, When));
            Assert.IsNull(Perform(new[] { 1.0 }, 2.5).Finish(Pose.identity, 0f, When));
        }

        static Take Small(DateTime when)
        {
            var samples = Enumerable.Range(0, Rate).Select(i => (short)(8000 * Math.Sin(i * 0.03))).ToArray();
            HandTrack hands = DemoTrack(1);
            hands.Home = new Pose(new Vector3(1, 2, 3), Quaternion.Euler(0, 40, 0));
            return new Take(new TakeInfo { RecordedAt = when, seconds = 1, soundDelay = 0.1f, guitarHeard = true }, samples, Rate, hands);
        }

        [Test]
        public void SavesListsLoadsAndDeletes()
        {
            Assert.IsEmpty(TakeLibrary.List());
            Take first = Small(When), second = Small(When.AddDays(1)), sameSecond = Small(When);
            foreach (Take take in new[] { first, second, sameSecond }) TakeLibrary.Save(take);

            List<TakeInfo> list = TakeLibrary.List();
            Assert.AreEqual(3, list.Count);
            Assert.AreEqual(second.Info.id, list[0].id, "newest first");
            StringAssert.StartsWith("2026-12-31_15-04-22", Path.GetFileName(first.Info.Folder));

            Take loaded = TakeLibrary.Load(list.Single(t => t.id == first.Info.id));
            CollectionAssert.AreEqual(first.Samples, loaded.Samples);
            Assert.AreEqual(Rate, loaded.SampleRate);
            Assert.AreEqual(0.1f, loaded.Info.soundDelay);
            Assert.AreEqual(first.Hands.Count, loaded.Hands.Count);
            Assert.AreEqual(first.Hands.Home, loaded.Hands.Home);
            HandFrame a = new HandFrame(Side.Right), b = new HandFrame(Side.Right);
            first.ReadHand(Side.Right, 0.6, Pose.identity, a);
            loaded.ReadHand(Side.Right, 0.6, Pose.identity, b);
            AssertSame(a, b, 1e-5f, 0.05f);

            loaded.Info.soundDelay = 0.2f;
            TakeLibrary.SaveInfo(loaded.Info);
            Assert.AreEqual(0.2f, TakeLibrary.List().Single(t => t.id == first.Info.id).soundDelay);

            TakeLibrary.Delete(loaded.Info);
            CollectionAssert.AreEquivalent(new[] { second.Info.id, sameSecond.Info.id }, TakeLibrary.List().Select(t => t.id));
        }

        [Test]
        public void DamagedAndUnfinishedTakesDoNoHarm()
        {
            Take good = Small(When), cut = Small(When.AddHours(1)), garbled = Small(When.AddHours(2));
            foreach (Take take in new[] { good, cut, garbled }) TakeLibrary.Save(take);
            foreach (string name in new[] { "sound.wav", "hands.bin" })
            {
                string file = Path.Combine(cut.Info.Folder, name);
                byte[] bytes = File.ReadAllBytes(file);
                File.WriteAllBytes(file, bytes.Take(bytes.Length / 2).ToArray());
                Assert.Throws<EndOfStreamException>(() => TakeLibrary.Load(cut.Info), name);
                File.WriteAllBytes(file, bytes);
            }
            File.WriteAllText(Path.Combine(garbled.Info.Folder, "take.json"), "{ not json");
            Directory.CreateDirectory(Path.Combine(_folder, ".saving-abc"));
            Directory.CreateDirectory(Path.Combine(_folder, "something else"));

            TakeLibrary.Folder = _folder;              // As after a restart.
            CollectionAssert.AreEquivalent(new[] { good.Info.id, cut.Info.id }, TakeLibrary.List().Select(t => t.id));
            Assert.IsFalse(Directory.Exists(Path.Combine(_folder, ".saving-abc")));
            Assert.IsTrue(Directory.Exists(garbled.Info.Folder), "what can't be read is left alone");
        }

        [Test]
        public void ListingWhileSavingLeavesTheNewTakeAlone()
        {
            Take take = Small(When);
            for (int i = 0; i < 10; i++)
            {
                TakeLibrary.Folder = Path.Combine(_folder, i.ToString());
                var saving = System.Threading.Tasks.Task.Run(() => TakeLibrary.Save(take));
                while (!saving.IsCompleted) TakeLibrary.List();
                Assert.IsNull(saving.Exception);
                Assert.AreEqual(1, TakeLibrary.List().Count);
            }
        }

        [Test]
        public void PlaysTheRightSoundFromAnyPlace()
        {
            var ramp = Enumerable.Range(0, Rate * 2).Select(i => (short)(i / 4)).ToArray();
            var take = new Take(new TakeInfo(), ramp, Rate, new HandTrack());
            var player = new GameObject("player").AddComponent<TakePlayer>();
            try
            {
                player.enabled = false;                // This test stands in for the audio thread.
                player.Prepare();
                int output = AudioSettings.outputSampleRate > 0 ? AudioSettings.outputSampleRate : 48000;
                float[] Hear(double seconds)
                {
                    var data = new float[(int)(seconds * output) * 2];
                    Array.Fill(data, 1f);
                    player.Fill(data, 2);
                    return data;
                }

                player.Open(take);
                Assert.AreEqual(0f, Hear(0.1).Max(), "silent until it plays");
                player.Play();
                float[] sound = Hear(0.5);
                float Expected(double second) => (float)(second * Rate / 4) * take.Gain / short.MaxValue;
                Assert.AreEqual(Expected(0.5), sound[sound.Length - 1], 0.001f);
                Assert.AreEqual(sound[sound.Length - 2], sound[sound.Length - 1], "both ears");

                player.Seek(1.5);
                Hear(0.02);
                Assert.AreEqual(Expected(1.6), Hear(0.09).Last(), 0.004f);

                double now = 100;
                int ended = 0;
                player.Ended += () => ended++;
                player.Pause();
                player.Seek(1.0);
                player.Play();
                while (ended == 0 && now < 110)
                {
                    Hear(0.02);
                    player.Tick(0.02, now += 0.02);
                    if (ended == 0) Assert.AreEqual(1.0 + now - 100, player.Position, 0.03);
                }
                Assert.AreEqual(1, ended);
                Assert.AreEqual(101, now, 0.05);
                Assert.IsFalse(player.IsPlaying);

                player.Play();
                Assert.AreEqual(0, player.Position, "starts over after the end");
            }
            finally { Object.DestroyImmediate(player.gameObject); }
        }

        [Test]
        public void ReplayedHandsGoThroughTheSameInterfaceAsLiveOnes()
        {
            var player = new GameObject("player").AddComponent<TakePlayer>();
            try
            {
                var hands = new TakeHands(player, () => Pose.identity);
                Assert.IsFalse(hands.IsAvailable);
                Take take = Small(When);
                take.Info.soundDelay = 0f;
                take.Hands.Home = Pose.identity;
                player.Open(take);
                player.Seek(0.4);
                Assert.IsTrue(hands.IsAvailable);
                var hand = new HandFrame(Side.Left) { Time = 77 };
                hands.Read(hand);
                AssertSame(Demo(0.4)[0], hand, 0.0005f, 0.5f);
                Assert.AreEqual(77, hand.Time, "the tracker's time must stay, or smoothing breaks");
            }
            finally { Object.DestroyImmediate(player.gameObject); }
        }
    }
}
