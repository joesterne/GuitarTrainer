using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;

namespace GuitarAR.Modes.Amp.Tests
{
    public class PhraseTests
    {
        const int Rate = 48000;
        readonly Random _random = new Random(4);

        float[] Room(float seconds, float loud = 0.001f) =>
            Enumerable.Range(0, (int)(seconds * Rate)).Select(_ => (float)(_random.NextDouble() * 2 - 1) * loud).ToArray();

        float[] Playing(float seconds, float loud = 0.1f)
        {
            float[] s = Room(seconds);
            for (int i = 0; i < s.Length; i++) s[i] += loud * MathF.Sin(i * 0.03f);
            return s;
        }

        static PhraseRecorder Feed(params float[][] parts)
        {
            var recorder = new PhraseRecorder(Rate);
            float[] all = parts.SelectMany(p => p).ToArray();
            var block = new float[256];
            for (int at = 0; at + 256 <= all.Length; at += 256)
            {
                Array.Copy(all, at, block, 0, 256);
                recorder.Process(block, 256);
            }
            return recorder;
        }

        [Test]
        public void StartsAtTheFirstNoteAndEndsAfterSilence()
        {
            PhraseRecorder r = Feed(Room(4), Playing(3), Room(2.5f));
            Assert.AreEqual(PhraseRecorder.Step.Done, r.Now);
            Assert.AreEqual(3.5f, r.Take().Length / (float)Rate, 0.15f, "the playing, with half a second of ringing out");
        }

        [Test]
        public void ShortRestsDoNotEndIt() =>
            Assert.AreEqual(5.5f, Feed(Room(2), Playing(2), Room(1.5f), Playing(1.5f), Room(2.5f)).Take().Length / (float)Rate, 0.15f);

        [Test]
        public void AKnockIsIgnored()
        {
            Assert.AreEqual(PhraseRecorder.Step.Waiting, Feed(Room(2), Playing(0.05f, 0.4f), Room(3)).Now);
            PhraseRecorder r = Feed(Room(2), Playing(0.05f, 0.4f), Room(3), Playing(2), Room(2.5f));
            Assert.AreEqual(2.5f, r.Take().Length / (float)Rate, 0.15f);
        }

        [Test]
        public void ANoisyRoomDoesNotStartIt()
        {
            Assert.AreEqual(PhraseRecorder.Step.Waiting, Feed(Room(5, 0.02f)).Now);
            Assert.AreEqual(PhraseRecorder.Step.NothingHeard, Feed(Room(22, 0.02f)).Now);
        }

        [Test]
        public void EndsByItselfWhenFullAndCanBeFinishedEarly()
        {
            PhraseRecorder r = Feed(Room(2), Playing(40));
            Assert.AreEqual(PhraseRecorder.Step.Done, r.Now);
            Assert.LessOrEqual(r.Take().Length, Rate * 30.5f);

            r = Feed(Room(2), Playing(2));
            Assert.AreEqual(PhraseRecorder.Step.Playing, r.Now);
            r.Finish();
            r.Process(Playing(0.1f), 4800);
            Assert.AreEqual(PhraseRecorder.Step.Done, r.Now);
        }

        [Test]
        public void RepeatsWithoutAClickAndAtAStandardLoudness()
        {
            var phrase = new Phrase(Playing(1, 0.02f), Rate);
            var twice = new float[phrase.Length * 2];
            phrase.Read(twice, twice.Length);
            Assert.AreEqual(0.5f, twice.Max(MathF.Abs), 0.05f);
            Assert.Less(MathF.Abs(twice[phrase.Length] - twice[phrase.Length - 1]), 0.001f);
            Assert.AreEqual(twice[1000], twice[phrase.Length + 1000]);
            Assert.IsTrue(new Phrase(new float[500], Rate).Length == 500, "silence must not divide by zero");
        }

        [TestCase(45), TestCase(57), TestCase(69)]
        public void DemoStringsAreInTune(int pitch)
        {
            var mix = new float[Rate];
            Phrase.Pluck(mix, Rate, 0, 1, pitch, 3);
            double wanted = 440 * Math.Pow(2, (pitch - 69) / 12.0), best = 0, at = 0;
            for (double cents = -60; cents <= 60; cents += 2)
            {
                double f = wanted * Math.Pow(2, cents / 1200), re = 0, im = 0;
                for (int i = 0; i < mix.Length; i++)
                {
                    re += mix[i] * Math.Cos(2 * Math.PI * f * i / Rate);
                    im += mix[i] * Math.Sin(2 * Math.PI * f * i / Rate);
                }
                if (re * re + im * im > best) { best = re * re + im * im; at = cents; }
            }
            Assert.AreEqual(0, at, 8, "cents");
        }

        // ---- Live sound and its delay ----

        /// <summary>A microphone that hears the speaker after a delay, in uneven portions, on a clock that is slightly off.</summary>
        sealed class Echo : IAmpInput
        {
            readonly List<float> _air = new List<float>();
            readonly Random _random = new Random(9);
            readonly int _delay, _portion;
            readonly float _loud, _noise, _drift;
            double _available;
            int _read;

            public Echo(float delayMs, int portion, float loud = 0.1f, float noise = 0.003f, float drift = 0)
            {
                _delay = (int)(delayMs * Rate / 1000);
                _portion = portion;
                _loud = loud;
                _noise = noise;
                _drift = drift;
            }

            public void Hear(float[] played)
            {
                _air.AddRange(played);
                _available += played.Length * (1 + _drift);
            }

            public int Read(float[] into, int count)
            {
                int ready = Math.Min(count, ((int)_available / _portion * _portion) - _read);
                for (int i = 0; i < ready; i++)
                {
                    // A clock that runs ahead has heard a little that was never played.
                    int from = Math.Min(_read + i - _delay, _air.Count - 1);
                    float sound = from >= 0 ? _air[from] * _loud : 0;
                    into[i] = sound + ((float)_random.NextDouble() * 2 - 1) * _noise;
                }
                _read += Math.Max(0, ready);
                return Math.Max(0, ready);
            }

            public void Dispose() { }
        }

        [TestCase(20f, 192), TestCase(140f, 256), TestCase(300f, 480)]
        public void MeasuresADelayThatIsKnown(float delay, int portion)
        {
            var echo = new Echo(delay, portion);
            var feed = new LiveFeed(echo, Rate);
            var check = new DelayCheck(Rate);
            var block = new float[256];
            for (int i = 0; i < 2000 && !check.Done; i++)
            {
                feed.Read(block, 256);
                check.Process(block, 256);
                echo.Hear(block);
            }
            Assert.IsTrue(check.Done);
            float? found = check.Milliseconds();
            Assert.IsNotNull(found);
            // The feed may add its own small reserve, which the player hears too.
            Assert.That(found.Value - delay, Is.InRange(0f, 25f));
        }

        [Test]
        public void SaysSoWhenItCannotHearTheClicks()
        {
            var check = new DelayCheck(Rate);
            while (!check.Done) check.Process(Room(0.02f, 0.05f), 480);
            Assert.IsNull(check.Milliseconds());
        }

        [TestCase(0f), TestCase(0.002f), TestCase(-0.002f)]
        public void LiveSoundFlowsAndDoesNotPileUp(float drift)
        {
            var tone = new Echo(0, 192, 1, 0, drift);
            var feed = new LiveFeed(tone, Rate);
            var block = new float[256];
            int silent = 0, total = Rate * 60 / 256;
            float phase = 0;
            // Half a second is already waiting, as after a hitch.
            tone.Hear(Enumerable.Repeat(0.3f, Rate / 2).ToArray());
            for (int b = 0; b < total; b++)
            {
                for (int i = 0; i < 256; i++) block[i] = 0.3f + 0.1f * MathF.Sin(phase += 0.05f);
                tone.Hear((float[])block.Clone());
                feed.Read(block, 256);
                if (b > 200 && block.Any(s => s == 0)) silent++;
            }
            Assert.IsFalse(feed.Broken);
            Assert.Less(silent, total / 100, "blocks with gaps");
            Assert.Less(feed.Waiting, Rate * 0.06f);
        }

        [Test]
        public void LiveLevelBringsQuietAndLoudGuitarsTogether()
        {
            float After(float loud)
            {
                var level = new LiveLevel(Rate);
                float peak = 0;
                for (int i = 0; i < 48000 * 15 / 480; i++)
                {
                    float[] s = Playing(0.01f, loud);
                    level.Process(s, s.Length);
                    peak = s.Max(MathF.Abs);
                }
                return peak;
            }
            Assert.That(After(0.04f), Is.InRange(0.3f, 0.6f));
            Assert.That(After(0.8f), Is.InRange(0.3f, 0.6f));
            Assert.Less(After(0f), 0.05f, "an empty room must not be turned up");
        }

        [Test]
        public void SettingsSurviveBeingSavedAndDamaged()
        {
            AmpSettings s = AmpSettings.Preset(2, 0.7f);
            Assert.AreEqual(s, UnityEngine.JsonUtility.FromJson<AmpSettings>(UnityEngine.JsonUtility.ToJson(s)).Checked());
            var bad = new AmpSettings { gain = 9, bass = float.NaN, volume = -3, speaker = (Speaker)12 };
            Assert.AreEqual(new AmpSettings { gain = 1 }, bad.Checked());
        }
    }
}
