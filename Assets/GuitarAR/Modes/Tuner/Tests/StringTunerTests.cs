using System;
using System.Linq;
using GuitarAR.Listening;
using GuitarAR.Tests;
using NUnit.Framework;

namespace GuitarAR.Modes.Tuner.Tests
{
    /// <summary>Feeds made-up guitar sound through the real listener into the tuner.</summary>
    public class StringTunerTests
    {
        static readonly Tuning Standard = Tuning.All[0];

        static StringTuner Listen(SyntheticGuitar guitar, StringTuner tuner = null)
        {
            tuner ??= new StringTuner(Standard);
            var tracker = new NoteTracker(45f);
            tracker.PitchRead += tuner.Hear;
            tracker.Process(guitar.Samples, SyntheticGuitar.Rate);
            return tuner;
        }

        [Test]
        public void MeasuresEveryStringOfEveryTuning([Range(0, 5)] int index, [Values(-40.0, -10.0, 0.0, 10.0, 40.0)] double cents)
        {
            Tuning tuning = Tuning.All[index];
            for (int s = 1; s <= 6; s++)
            {
                StringTuner tuner = Listen(new SyntheticGuitar(2.5, seed: s).Pluck(0.4, tuning.Midi(s) + cents / 100.0, 2.0), new StringTuner(tuning));
                Assert.AreEqual(s, tuner.String, tuning.Name);
                Assert.AreEqual(cents, tuner[s].Cents, 2.0, $"{tuning.Name}, string {s}");
                Assert.AreEqual(cents == 0.0, tuner[s].InTune, $"{tuning.Name}, string {s}");
            }
        }

        [Test]
        public void RemembersEachStringAndSaysWhenAllAreInTune()
        {
            var guitar = new SyntheticGuitar(13.0);
            for (int s = 6; s >= 1; s--) guitar.Pluck(0.5 + (6 - s) * 2.0, Standard.Midi(s) + (s == 3 ? 0.2 : 0.0), 1.6);
            StringTuner tuner = Listen(guitar);
            CollectionAssert.AreEqual(new[] { true, true, false, true, true, true }, Enumerable.Range(1, 6).Select(s => tuner[s].InTune));
            Assert.AreEqual(20f, tuner[3].Cents, 2f);
            Assert.IsFalse(tuner.AllInTune);
            Listen(new SyntheticGuitar(2.5).Pluck(0.5, Standard.Midi(3), 1.6), tuner);
            Assert.IsTrue(tuner.AllInTune);
        }

        [Test]
        public void AStringBelowItsNeighbourCanBeChosen()
        {
            // A new sixth string can be as low as this.
            var tuner = new StringTuner(Standard) { Only = 6 };
            Listen(new SyntheticGuitar(2.5).Pluck(0.5, 33.0, 1.8), tuner);
            Assert.AreEqual(6, tuner.String);
            Assert.AreEqual(-700f, tuner[6].Cents, 3f);

            // B wound down to G would be taken for the third string.
            tuner = new StringTuner(Standard) { Only = 2 };
            Listen(new SyntheticGuitar(2.5).Pluck(0.5, 55.0, 1.8), tuner);
            Assert.AreEqual(-400f, tuner[2].Cents, 3f);
            Assert.IsFalse(tuner[3].Heard);
        }

        [Test]
        public void FollowsAStringThatIsWoundPastAnotherNote()
        {
            // The fourth string is wound from D up past the third string's G, plucked again on the way.
            var tuner = new StringTuner(Standard);
            double time = 0.0;
            for (float pitch = 50f; pitch < 55f; pitch += 0.02f, time += 0.01)
            {
                if ((int)(pitch * 50) % 100 == 0) time += 1.0;
                tuner.Hear(new PitchReading(time, Estimate(pitch), -30f));
            }
            Assert.AreEqual(4, tuner.String);
            Assert.IsFalse(tuner[3].Heard);
        }

        [Test]
        public void AFadingStringsOvertoneIsNotAnotherString()
        {
            var tuner = new StringTuner(Standard);
            double time = 0.0;
            void Play(float pitch, double seconds)
            {
                for (double end = time + seconds; time < end; time += 0.01) tuner.Hear(new PitchReading(time, Estimate(pitch), -30f));
            }
            Play(40f, 1.0);
            Play(64f, 0.15);
            Assert.AreEqual(6, tuner.String);
            Assert.IsFalse(tuner[1].Heard);
            Play(64f, 0.5);
            Assert.AreEqual(1, tuner.String, "but the first string really can follow the sixth");
        }

        [Test]
        public void NoticesSilenceAndKeepsTheResult()
        {
            var tuner = new StringTuner(Standard);
            for (int i = 0; i < 60; i++) tuner.Hear(new PitchReading(i * 0.01 - 0.4, Estimate(45.1f), -30f));
            tuner.Advance(1.0);
            tuner.Advance(1.1);
            Assert.IsTrue(tuner.Sounding, "a slow microphone is not silence");
            tuner.Advance(1.5);
            Assert.IsFalse(tuner.Sounding);
            Assert.AreEqual(10f, tuner[5].Cents, 0.1f);
        }

        [Test]
        public void IgnoresRoomNoiseAndKnocks()
        {
            StringTuner tuner = Listen(new SyntheticGuitar(4.0, 0.005).Knock(1.0).Knock(2.0));
            Assert.AreEqual(0, tuner.String);
        }

        [Test]
        public void MeasuresAStringWhileANeighbourRingsQuietly([Range(1, 5)] int ringing)
        {
            var guitar = new SyntheticGuitar(3.0).Pluck(0.2, Standard.Midi(ringing), 2.8, 0.006).Pluck(0.5, Standard.Midi(6) - 0.15, 2.0);
            Assert.AreEqual(-15f, Listen(guitar)[6].Cents, 4f);
        }

        static PitchEstimate Estimate(float pitch) => new PitchEstimate((float)Pitch.ToFrequency(pitch), 1f);
    }
}
