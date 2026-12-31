using System;
using System.Collections.Generic;
using System.Linq;
using GuitarAR.Listening;
using NUnit.Framework;

namespace GuitarAR.Tests
{
    public class NoteTrackerTests
    {
        static List<DetectedNote> Listen(SyntheticGuitar guitar, int chunk = 667)
        {
            var notes = new List<DetectedNote>();
            var tracker = new NoteTracker();
            tracker.NoteStarted += notes.Add;
            for (int i = 0; i < guitar.Samples.Length; i += chunk)
                tracker.Process(guitar.Samples.Skip(i).Take(chunk).ToArray(), SyntheticGuitar.Rate);
            return notes;
        }

        static void AssertNotes(List<DetectedNote> heard, IEnumerable<int> midi, double first, double gap, double tolerance)
        {
            Assert.AreEqual(string.Join(" ", midi.Select(Pitch.Name)), string.Join(" ", heard.Select(n => n.Name)));
            for (int i = 0; i < heard.Count; i++) Assert.AreEqual(first + i * gap, heard[i].Time, tolerance, $"time of note {i}");
        }

        [Test]
        public void HearsEveryNoteOnTheNeckOnce([Values(0.1, 0.02)] double volume)
        {
            for (int midi = 38; midi <= 88; midi++)
            {
                List<DetectedNote> notes = Listen(new SyntheticGuitar(1.6).Pluck(0.5, midi + 0.1, 0.8, volume));
                AssertNotes(notes, new[] { midi }, 0.5, 0.0, 0.01);
                Assert.AreEqual(10f, notes[0].Cents, 8f, Pitch.Name(midi));
                Assert.IsTrue(notes[0].Plucked);
            }
        }

        [Test]
        public void FollowsAScale([Values(0.5, 0.25, 0.15)] double gap)
        {
            int[] scale = { 40, 43, 45, 47, 50, 52, 55, 57, 59, 62, 64, 67 };
            var guitar = new SyntheticGuitar(1.0 + gap * scale.Length);
            for (int i = 0; i < scale.Length; i++) guitar.Pluck(0.5 + i * gap, scale[i], gap);
            AssertNotes(Listen(guitar), scale, 0.5, gap, 0.025);
        }

        [Test]
        public void CountsRepeatsOfOneNote([Values(0.5, 0.25, 0.15)] double gap, [Values(40, 45, 69)] int midi)
        {
            // Each seed lines the overtones up differently, and that decides how visible a repeat is.
            for (int seed = 1; seed <= 4; seed++)
            {
                var guitar = new SyntheticGuitar(1.0 + gap * 8, seed: seed);
                for (int i = 0; i < 8; i++) guitar.Pluck(0.5 + i * gap, midi, gap);
                AssertNotes(Listen(guitar), Enumerable.Repeat(midi, 8), 0.5, gap, 0.015);
            }
        }

        [Test]
        public void VibratoIsOneNote([Values(45, 59, 69)] int midi)
        {
            AssertNotes(Listen(new SyntheticGuitar(3.0).Pluck(0.5, midi, 2.0, vibratoCents: 25.0)), new[] { midi }, 0.5, 0.0, 0.01);
        }

        [Test]
        public void HearsTheNewestStringWhileOthersRing()
        {
            int[] strings = { 40, 45, 50, 55, 59 };
            var guitar = new SyntheticGuitar(3.0);
            for (int i = 0; i < strings.Length; i++) guitar.Pluck(0.5 + i * 0.4, strings[i], 3.0);
            AssertNotes(Listen(guitar), strings, 0.5, 0.4, 0.02);
        }

        [Test]
        public void AFadingNoteIsNotHeardTwice()
        {
            AssertNotes(Listen(new SyntheticGuitar(7.0).Pluck(0.5, 40, 2.5).Pluck(3.5, 59, 3.0)), new[] { 40, 59 }, 0.5, 3.0, 0.01);
        }

        [Test]
        public void HearsAPitchChangeWithoutAPluck()
        {
            // Same loudness and no pick click: the string just gets shorter, as in a hammer-on.
            var samples = new float[SyntheticGuitar.Rate];
            double phase = 0.0;
            for (int i = 4800; i < samples.Length; i++)
            {
                phase += 2.0 * Math.PI * Pitch.ToFrequency(i < 24000 ? 57 : 59) / SyntheticGuitar.Rate;
                samples[i] = (float)(0.05 * (Math.Sin(phase) + 0.5 * Math.Sin(2.0 * phase)));
            }
            var notes = new List<DetectedNote>();
            var tracker = new NoteTracker();
            tracker.NoteStarted += notes.Add;
            tracker.Process(samples, SyntheticGuitar.Rate);
            CollectionAssert.AreEqual(new[] { 57, 59 }, notes.Select(n => n.Midi));
            Assert.IsFalse(notes[1].Plucked);
            Assert.AreEqual(0.5, notes[1].Time, 0.04);
            Assert.AreEqual(0.4, notes[0].Duration, 0.05);
        }

        [Test]
        public void IgnoresNoiseKnocksAndClicks()
        {
            Assert.IsEmpty(Listen(new SyntheticGuitar(4.0, 0.005)));
            Assert.IsEmpty(Listen(new SyntheticGuitar(2.0).Knock(0.5).Knock(1.2)));
            Assert.IsEmpty(Listen(new SyntheticGuitar(2.0).Click(0.5, 7000).Click(1.0, 7000)));
        }

        [Test]
        public void AClickJustBeforeANoteDoesNotShiftItsTime()
        {
            var guitar = new SyntheticGuitar(2.5);
            for (int i = 0; i < 4; i++) guitar.Click(0.5 + i * 0.5, 7000).Pluck(0.53 + i * 0.5, 45, 0.3);
            AssertNotes(Listen(guitar), Enumerable.Repeat(45, 4), 0.53, 0.5, 0.01);
        }

        [Test]
        public void ReportsNotesSoonAfterTheyArePlayed()
        {
            var tracker = new NoteTracker();
            double fed = 0.0, reported = 0.0;
            tracker.NoteStarted += _ => reported = fed;
            float[] samples = new SyntheticGuitar(1.0).Pluck(0.5, 40).Samples;
            for (int i = 0; i < samples.Length; i += 480)
            {
                fed = (i + 480.0) / SyntheticGuitar.Rate;
                tracker.Process(samples.Skip(i).Take(480).ToArray(), SyntheticGuitar.Rate);
            }
            Assert.That(reported - 0.5, Is.InRange(0.03, 0.09));
        }
    }

    public class NoteGraderTests
    {
        static DetectedNote Play(double time, float pitch) => new DetectedNote { Time = time, Pitch = pitch };
        static ExpectedNote[] Notes(params int[] midi) => midi.Select((m, i) => new ExpectedNote(1.0 + i * 0.5, m)).ToArray();

        [Test]
        public void GradesPitchTimingMissesAndExtras()
        {
            var grader = new NoteGrader(Notes(40, 45, 50, 55, 59));
            grader.Hear(Play(1.02, 40.1f));
            grader.Hear(Play(1.40, 45f));
            grader.Hear(Play(2.10, 50f));
            grader.Hear(Play(2.51, 56f));
            grader.Hear(Play(9.0, 60f));
            grader.FinishNow();

            Assert.IsTrue(grader.IsFinished);
            CollectionAssert.AreEqual(new[] { NoteTiming.OnTime, NoteTiming.Early, NoteTiming.Late }, grader.Grades.Take(3).Select(g => g.Timing));
            Assert.AreEqual(10f, grader.Grades[0].CentsOff, 0.1f);
            Assert.AreEqual(NoteOutcome.WrongPitch, grader.Grades[3].Outcome);
            Assert.AreEqual(1, grader.Grades[3].SemitonesOff);
            Assert.AreEqual(NoteOutcome.Missed, grader.Grades[4].Outcome);

            GradeSummary s = grader.Summarise();
            Assert.AreEqual((3, 1, 1, 1, 1), (s.Correct, s.OnTime, s.WrongPitch, s.Missed, s.Extra));
            Assert.AreEqual(0.6f, s.PitchAccuracy, 0.001f);
        }

        [Test]
        public void ACorrectedSlipCountsAsCorrect()
        {
            var grader = new NoteGrader(Notes(40));
            grader.Hear(Play(1.0, 41f));
            grader.Hear(Play(1.15, 40f));
            Assert.AreEqual(NoteOutcome.Correct, grader.Grades[0].Outcome);
            Assert.AreEqual(1, grader.ExtraCount);
        }

        [Test]
        public void ARepeatedNoteGoesToTheNearestBeat()
        {
            var grader = new NoteGrader(Enumerable.Range(0, 4).Select(i => new ExpectedNote(1.0 + i * 0.125, 45)));
            grader.Hear(Play(1.01, 45f));
            grader.Hear(Play(1.26, 45f));
            grader.Hear(Play(1.37, 45f));
            grader.FinishNow();
            Assert.AreEqual(NoteOutcome.Missed, grader.Grades[1].Outcome);
            Assert.AreEqual(3, grader.Summarise().Correct);
        }

        [Test]
        public void WaitsForLateNewsBeforeCallingANoteMissed()
        {
            var grader = new NoteGrader(Notes(40));
            grader.Advance(1.4);
            Assert.IsNull(grader.Grades[0]);
            grader.Hear(Play(1.2, 40f));
            Assert.AreEqual(NoteTiming.Late, grader.Grades[0].Timing);
        }

        [Test]
        public void SkipsChordsAndKeepsTheOrderGiven()
        {
            var expected = new[] { new ExpectedNote(2.0, 52), new ExpectedNote(1.0, 40), new ExpectedNote(1.0, 47) };
            var grader = new NoteGrader(expected);
            grader.Hear(Play(2.0, 52f));
            Assert.IsTrue(grader.IsFinished);
            CollectionAssert.AreEqual(new[] { NoteOutcome.Correct, NoteOutcome.Skipped, NoteOutcome.Skipped }, grader.Grades.Select(g => g.Outcome));
            Assert.AreEqual(1, grader.Summarise().Judged);
        }
    }

    public class StreamClockTests
    {
        [Test]
        public void SeesThroughUnevenDelivery()
        {
            var clock = new StreamClock();
            var random = new Random(3);
            double sent = 0.0;
            for (int i = 0; i < 500; i++)
            {
                double now = 10.0 + (i + 1) / 72.0;
                double available = now - 10.0 - random.NextDouble() * 0.03;
                int count = (int)((available - sent) * 48000);
                if (count <= 0) continue;
                sent += count / 48000.0;
                Assert.IsFalse(clock.Add(count, 48000, now));
            }
            Assert.AreEqual(10.0, clock.StreamStart, 0.004);
            Assert.IsTrue(clock.Add(480, 48000, 60.0), "a long gap is an interruption");
            Assert.AreEqual(59.99, clock.StreamStart, 0.001);
        }
    }
}
