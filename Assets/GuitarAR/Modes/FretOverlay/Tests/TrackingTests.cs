using System;
using System.Collections.Generic;
using GuitarAR.Modes.FretOverlay;
using NUnit.Framework;
using Unity.Collections;
using Unity.Mathematics;
using UnityEngine;

namespace GuitarAR.Tests
{
    /// <summary>
    /// Runs the whole sticker pipeline on simulated camera images and measures the result where it
    /// matters, at the frets. Real cameras will do worse, so the limits leave no excuse for doing badly here.
    /// </summary>
    public class TrackingTests
    {
        const double Rate = 60;
        // From taking the picture to showing the result: Meta quotes 20-40 ms for the camera, plus a frame or so.
        const double Delay = 0.050;

        SimulatedCamera _camera;
        StickerDetector _detector;

        [SetUp]
        public void SetUp()
        {
            _camera = new SimulatedCamera();
            _detector = new StickerDetector(SimulatedCamera.Width, SimulatedCamera.Height);
        }

        [TearDown]
        public void TearDown()
        {
            _camera.Dispose();
            _detector.Dispose();
        }

        // Neck to the player's left, tilted up a little, fretboard facing away.
        static readonly Pose Rest = new Pose(new Vector3(-0.42f, 1.16f, 0.28f),
            Quaternion.LookRotation(new Vector3(1f, -0.25f, 0.05f), new Vector3(0.05f, 0.15f, 1f)));

        // One sticker on the headstock and one on the body beside the neck joint, each turned roughly towards the eyes.
        static readonly (int id, Rigid onNeck)[] Stickers =
        {
            (0, OnNeck(new Vector3(0.03f, -0.01f, -0.09f), new Vector3(-0.8f, 0.45f, -0.15f), 12)),
            (2, OnNeck(new Vector3(0.07f, -0.02f, 0.40f), new Vector3(-0.95f, 0.2f, 0.1f), -20))
        };

        static Rigid OnNeck(Vector3 at, Vector3 intoGuitar, float turn) =>
            new Rigid(new Pose(at, Quaternion.LookRotation(intoGuitar, Vector3.forward) * Quaternion.Euler(0, 0, turn)));

        static Rigid Still(double t) => new Rigid(Rest);

        /// <summary>Breathing and swaying, plus a small bounce in time with strumming.</summary>
        static Rigid Playing(double t)
        {
            var move = new Vector3((float)(0.010 * math.sin(t * 1.6)), (float)(0.008 * math.sin(t * 2.3) + 0.0015 * math.sin(t * 12.6)),
                (float)(0.006 * math.sin(t * 1.1)));
            var turn = Quaternion.Euler((float)(1.5 * math.sin(t * 1.3)), (float)(1.2 * math.sin(t * 0.9)), (float)(2.0 * math.sin(t * 1.9)));
            return new Rigid(new Pose(Rest.position + move, turn * Rest.rotation));
        }

        static Rigid Head(double t, double sway)
        {
            var eye = new Vector3((float)(-0.10 + sway * math.sin(t * 1.9)), (float)(1.52 + sway * 0.6 * math.sin(t * 1.2)), (float)(0.04 + sway * math.cos(t * 1.5)));
            Vector3 target = Rest.position + Rest.rotation * new Vector3(0.03f, 0f, 0.21f);
            return new Rigid(new Pose(eye, Quaternion.LookRotation(target - eye, Vector3.forward)));
        }

        List<(int, Func<double, Rigid>)> Attached(Func<double, Rigid> neck, params int[] which)
        {
            var list = new List<(int, Func<double, Rigid>)>();
            foreach (int i in which) list.Add((Stickers[i].id, t => neck(t) * Stickers[i].onNeck));
            return list;
        }

        StickerLayout Learn(out double pixelError)
        {
            var learner = new LayoutLearner();
            Func<double, Rigid> head = t => Head(t * 3, 0.10);
            for (int i = 0; !learner.Ready && i < 200; i++)
            {
                double t = i * 0.05;
                _camera.Draw(t, head, Attached(Playing, 0, 1));
                _detector.Pixels.CopyFrom(_camera.Image);
                _detector.Begin(false);
                _detector.TryFinish(out var found, true);
                learner.Add(SimulatedCamera.View(head(t)), found.AsArray());
            }
            Assert.IsTrue(learner.Ready, "both stickers should be seen together often enough");
            return learner.Solve(out pixelError);
        }

        struct Result
        {
            public double Seen, Accuracy, Shown, Worst, Shake;
            public override string ToString() =>
                $"located {Seen:P0}, error {Accuracy:0.00} mm, error as shown {Shown:0.00} mm (worst {Worst:0.00}), shake {Shake:0.000} mm";
        }

        sealed class Recording
        {
            public Func<double, Rigid> Neck;
            public readonly List<(double time, CameraView view, StickerSighting[] seen)> Images = new List<(double, CameraView, StickerSighting[])>();
        }

        Recording Record(Func<double, Rigid> neck, double headSway, double seconds, params int[] which)
        {
            var recording = new Recording { Neck = neck };
            Func<double, Rigid> head = t => Head(t, headSway);
            var stickers = Attached(neck, which);
            var random = new Unity.Mathematics.Random(5);
            for (int f = 0; f < seconds * Rate; f++)
            {
                double t = f / Rate;
                _camera.Draw(t, head, stickers);
                _detector.Pixels.CopyFrom(_camera.Image);
                _detector.Begin(false);
                _detector.TryFinish(out var found, true);
                // The headset doesn't know its own position perfectly either.
                Rigid pose = head(t);
                pose.Position += random.NextDouble3Direction() * 0.0002;
                pose.Rotation = math.mul(Rigid.Turn(random.NextDouble3Direction() * 0.0003), pose.Rotation);
                recording.Images.Add((t, SimulatedCamera.View(pose), found.AsArray().ToArray()));
            }
            return recording;
        }

        /// <summary>Errors are averaged over the outer strings at frets 1, 5 and 12.</summary>
        static Result Follow(Recording recording, StickerLayout layout, GuitarTracker tracker = null)
        {
            tracker ??= new GuitarTracker();
            GuitarNeckShape shape = GuitarNeckShape.Standard;
            tracker.SetLayout(layout, new double3(0, 0, shape.FretDistance(7)));
            var points = new List<double3>();
            foreach (int fret in new[] { 1, 5, 12 })
                foreach (int s in new[] { 1, 6 }) points.Add((float3)shape.NotePosition(s, fret));

            int located = 0, measured = 0, shakes = 0, run = 0;
            double sum = 0, shown = 0, worst = 0, shake = 0;
            var e1 = new double3[points.Count];
            var e2 = new double3[points.Count];
            foreach (var (t, view, sightings) in recording.Images)
            {
                using var seen = new NativeArray<StickerSighting>(sightings, Allocator.Temp);
                tracker.Update(t, view, seen);
                if (!tracker.IsTracking) { run = 0; continue; }
                located++;
                if (located < 30) continue;
                run++;
                Rigid now = tracker.Pose, later = tracker.PoseAt(t + Delay);
                for (int i = 0; i < points.Count; i++)
                {
                    double3 error = later.Apply(points[i]) - recording.Neck(t + Delay).Apply(points[i]);
                    sum += math.distancesq(now.Apply(points[i]), recording.Neck(t).Apply(points[i]));
                    shown += math.lengthsq(error);
                    worst = math.max(worst, math.length(error));
                    measured++;
                    if (run > 2)
                    {
                        shake += math.lengthsq(error - 2 * e1[i] + e2[i]) / 6;
                        shakes++;
                    }
                    e2[i] = e1[i];
                    e1[i] = error;
                }
            }
            return new Result
            {
                Seen = (double)located / recording.Images.Count, Accuracy = 1000 * math.sqrt(sum / math.max(1, measured)),
                Shown = 1000 * math.sqrt(shown / math.max(1, measured)), Worst = 1000 * worst,
                Shake = 1000 * math.sqrt(shake / math.max(1, shakes))
            };
        }

        static StickerLayout TrueLayout()
        {
            var layout = new StickerLayout();
            foreach (var (id, onNeck) in Stickers) layout.Stickers[id] = onNeck;
            return layout;
        }

        [Test]
        public void FindsStickersToAFractionOfAPixelAndNothingElse()
        {
            double squares = 0;
            int count = 0, found = 0, expected = 0, frames = 60;
            var clock = new System.Diagnostics.Stopwatch();
            for (int f = 0; f < frames; f++)
            {
                double t = f * 0.11;
                Rigid head = Head(t, 0.08);
                _camera.Draw(t, x => Head(x, 0.08), Attached(Playing, 0, 1));
                if (f >= 10) clock.Start();
                _detector.Pixels.CopyFrom(_camera.Image);
                _detector.Begin(false);
                _detector.TryFinish(out var seen, true);
                clock.Stop();
                foreach (var (_, onNeck) in Stickers)
                {
                    bool inside = true;
                    for (int i = 0; i < 4; i++)
                        inside &= SimulatedCamera.View(head).TryProject((Playing(t) * onNeck).Apply(StickerLayout.Corner(i) * 1.3), out double2 p) &&
                                  math.all(p > 4) && math.all(p < new double2(SimulatedCamera.Width, SimulatedCamera.Height) - 4);
                    if (inside) expected++;
                }
                foreach (StickerSighting s in seen.AsArray())
                {
                    int which = Array.FindIndex(Stickers, x => x.id == s.Id);
                    Assert.GreaterOrEqual(which, 0, "found a sticker that isn't there");
                    found++;
                    for (int i = 0; i < 4; i++)
                    {
                        SimulatedCamera.View(head).TryProject((Playing(t) * Stickers[which].onNeck).Apply(StickerLayout.Corner(i)), out double2 truth);
                        squares += math.lengthsq(truth - s[i]) / 2;
                        count++;
                    }
                }
            }
            double rms = math.sqrt(squares / count);
            Debug.Log($"NECK_RESULT detector: found {found} of {expected} in view, corner error {rms:0.000} px, {clock.Elapsed.TotalMilliseconds / (frames - 10):0.0} ms per image on this PC");
            Assert.Greater(found, expected * 0.97);
            Assert.Less(rms, 0.35);
        }

        [Test]
        public void LookingOnlyWhereStickersShouldBeGivesTheSameAnswerFaster()
        {
            var tracker = new GuitarTracker();
            tracker.SetLayout(TrueLayout(), 0);
            var areas = new List<RectInt>();
            var clock = new System.Diagnostics.Stopwatch();
            int compared = 0;
            for (int f = 0; f < 60; f++)
            {
                double t = f / Rate;
                _camera.Draw(t, x => Head(x, 0.02), Attached(Playing, 0, 1));
                CameraView view = SimulatedCamera.View(Head(t, 0.02));
                _detector.Pixels.CopyFrom(_camera.Image);
                _detector.Begin(false);
                _detector.TryFinish(out var everywhere, true);
                StickerSighting[] full = everywhere.AsArray().ToArray();
                areas.Clear();
                tracker.LikelyAreas(t, view, areas);
                if (areas.Count > 0)
                {
                    clock.Start();
                    _detector.Begin(false, areas);
                    _detector.TryFinish(out var nearby, true);
                    clock.Stop();
                    Assert.AreEqual(full.Length, nearby.Length);
                    foreach (StickerSighting s in nearby.AsArray())
                        Assert.Less(math.distance(s[0], Array.Find(full, x => x.Id == s.Id)[0]), 0.05);
                    compared++;
                }
                using var seen = new NativeArray<StickerSighting>(full, Allocator.Temp);
                tracker.Update(t, view, seen);
            }
            Debug.Log($"NECK_RESULT looking only near stickers: {clock.Elapsed.TotalMilliseconds / compared:0.00} ms per image on this PC");
            Assert.Greater(compared, 50);
        }

        [Test]
        public void NoticesAnUpsideDownImage()
        {
            _camera.Draw(0, x => Head(x, 0), Attached(Still, 0, 1));
            _detector.Pixels.CopyFrom(_camera.Image);
                _detector.Begin(true);
            _detector.TryFinish(out var found, true);
            Assert.AreEqual(0, found.Length);
            Assert.IsTrue(_detector.SawMirrored);
        }

        [Test]
        public void LearnsWhereTheStickersAreAndFollowsThePlayer()
        {
            StickerLayout learned = Learn(out double pixels);
            Rigid truth = Stickers[0].onNeck.Inverse() * Stickers[1].onNeck;
            Rigid second = learned.Stickers[Stickers[1].id];
            double off = 1000 * math.distance(truth.Position, second.Position);
            double turned = math.degrees(math.length(Rigid.TurnOf(math.mul(second.Rotation, math.transpose(truth.Rotation)))));
            Debug.Log($"NECK_RESULT layout: second sticker {off:0.00} mm and {turned:0.00} degrees off, views agree to {pixels:0.00} px");
            Assert.Less(off, 3);

            // Calibration happens in the frame of the first sticker. Express everything in the neck's frame.
            learned.ChangeFrame(Stickers[0].onNeck.Inverse());
            Result playing = Follow(Record(Playing, 0.02, 5, 0, 1), learned);
            Debug.Log($"NECK_RESULT two stickers, playing: {playing}");
            Assert.Greater(playing.Seen, 0.95);
            Assert.Less(playing.Shown, 2);
            Assert.Less(playing.Worst, 5);
            Assert.Less(playing.Shake, 0.3);
        }

        [Test]
        public void HoldsSteadyWhileTheGuitarIsStill()
        {
            Result two = Follow(Record(Still, 0.02, 3, 0, 1), TrueLayout());
            Debug.Log($"NECK_RESULT two stickers, still: {two}");
            Assert.Less(two.Shown, 0.6);
            Assert.Less(two.Shake, 0.25);
        }

        [Test]
        public void ManagesWithOneSticker([Values(0, 1)] int which)
        {
            Result still = Follow(Record(Still, 0.02, 3, which), TrueLayout());
            Result playing = Follow(Record(Playing, 0.02, 5, which), TrueLayout());
            Debug.Log($"NECK_RESULT one sticker ({(which == 0 ? "headstock" : "body")}), still: {still}");
            Debug.Log($"NECK_RESULT one sticker ({(which == 0 ? "headstock" : "body")}), playing: {playing}");
            Assert.Greater(playing.Seen, 0.9);
            Assert.Less(playing.Shown, 4);
        }
    }
}
