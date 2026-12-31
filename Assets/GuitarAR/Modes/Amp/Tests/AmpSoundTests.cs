using System;
using System.Linq;
using NUnit.Framework;

namespace GuitarAR.Modes.Amp.Tests
{
    public class AmpSoundTests
    {
        const int Rate = 48000;
        static readonly AmpSettings Flat = new AmpSettings(0, 0.5f, 0.5f, 0.5f, 0, 0.5f, Speaker.None);

        static float[] Tone(float frequency, float loud, float seconds = 1) =>
            Enumerable.Range(0, (int)(Rate * seconds)).Select(i => loud * MathF.Sin(2 * MathF.PI * frequency * i / Rate)).ToArray();

        static float[] Through(float[] input, AmpSettings settings)
        {
            var samples = (float[])input.Clone();
            new AmpSound(Rate).Process(samples, samples.Length, settings);
            return samples;
        }

        /// <summary>How much of one frequency is in the second half, once everything has settled.</summary>
        static float Amount(float[] samples, float frequency)
        {
            double re = 0, im = 0;
            int from = samples.Length / 2, count = samples.Length - from;
            for (int i = from; i < samples.Length; i++)
            {
                double window = 0.5 - 0.5 * Math.Cos(2 * Math.PI * (i - from) / count), angle = 2 * Math.PI * frequency * i / Rate;
                re += samples[i] * window * Math.Cos(angle);
                im += samples[i] * window * Math.Sin(angle);
            }
            return (float)(4 * Math.Sqrt(re * re + im * im) / count);
        }

        static AmpSettings With(Knob knob, float value)
        {
            AmpSettings settings = Flat;
            settings[knob] = value;
            return settings;
        }

        [TestCase(Knob.Bass, 90f, 3000f)]
        [TestCase(Knob.Middle, 600f, 8000f)]
        [TestCase(Knob.Treble, 6000f, 150f)]
        public void ToneKnobsChangeTheirOwnPartOfTheSound(Knob knob, float own, float other)
        {
            float Change(float f) => 20 * MathF.Log10(Amount(Through(Tone(f, 0.05f), With(knob, 1)), f) / Amount(Through(Tone(f, 0.05f), With(knob, 0)), f));
            Assert.Greater(Change(own), 12, "decibels between lowest and highest");
            Assert.Less(MathF.Abs(Change(other)), 4);
        }

        [Test]
        public void GainAddsOvertonesWithoutGettingMuchLouder()
        {
            float[] clean = Through(Tone(220, 0.12f), With(Knob.Gain, 0)), dirty = Through(Tone(220, 0.12f), With(Knob.Gain, 0.9f));
            Assert.Less(Amount(clean, 660) / Amount(clean, 220), 0.05f);
            Assert.Greater(Amount(dirty, 660) / Amount(dirty, 220), 0.15f);
            float Loudness(float[] s) => MathF.Sqrt(s.Skip(Rate / 2).Average(x => x * x));
            Assert.That(Loudness(dirty) / Loudness(clean), Is.InRange(0.5f, 2.5f));
        }

        [Test]
        public void DistortionDoesNotFoldBackAsFalseNotes()
        {
            // The 11th overtone of 4700 Hz is above what 48 kHz can hold, and would come back at 3700 Hz.
            float[] samples = Through(Tone(4700, 0.3f), With(Knob.Gain, 1));
            Assert.Less(Amount(samples, 3700) / Amount(samples, 4700), 0.01f);
        }

        [Test]
        public void SpeakersSoundDifferentAndTakeTheFizzAway()
        {
            float Fizz(Speaker speaker)
            {
                AmpSettings s = Flat;
                s.speaker = speaker;
                return Amount(Through(Tone(9000, 0.1f), s), 9000);
            }
            Assert.Less(Fizz(Speaker.Small), Fizz(Speaker.None) * 0.25f);
            Assert.Less(Fizz(Speaker.Big), Fizz(Speaker.Small));
        }

        [Test]
        public void VolumeZeroIsSilentAndNothingIsEverTooLoud()
        {
            Assert.Less(Through(Tone(220, 0.5f), With(Knob.Volume, 0)).Max(MathF.Abs), 1e-6f);
            var everything = new AmpSettings(1, 1, 1, 1, 1, 1, Speaker.Big);
            Assert.LessOrEqual(Through(Tone(110, 3f), everything).Max(MathF.Abs), 0.9f);
        }

        [Test]
        public void ReverbRingsOnAndThenEnds()
        {
            float[] input = Tone(440, 0.3f, 4);
            Array.Clear(input, Rate / 2, input.Length - Rate / 2);
            float After(float reverb, float seconds) => Through(input, With(Knob.Reverb, reverb)).Skip((int)(seconds * Rate)).Take(4800).Max(MathF.Abs);
            Assert.Greater(After(1, 0.7f), 0.01f);
            Assert.Less(After(0, 0.7f), 0.001f);
            Assert.Less(After(1, 3.8f), 0.0005f);
        }

        [Test]
        public void QuietRoomStaysQuietEvenAtHighGain()
        {
            var random = new Random(1);
            float[] hiss = Enumerable.Range(0, Rate).Select(_ => (float)(random.NextDouble() - 0.5) * 0.004f).ToArray();
            Assert.Less(Through(hiss, With(Knob.Gain, 1)).Skip(Rate / 2).Max(MathF.Abs), 0.01f);
        }

        [Test]
        public void RecoversFromBrokenSamples()
        {
            var amp = new AmpSound(Rate);
            var bad = new[] { float.NaN, float.PositiveInfinity, 1e30f, float.NegativeInfinity };
            amp.Process(bad, bad.Length, AmpSettings.Preset(2, 1));
            float[] good = Tone(220, 0.2f);
            amp.Process(good, good.Length, AmpSettings.Preset(2, 1));
            Assert.IsTrue(good.All(float.IsFinite));
            Assert.Greater(good.Max(), 0.1f);
        }

        [Test]
        public void TurningAKnobQuicklyDoesNotClick()
        {
            var amp = new AmpSound(Rate);
            float[] samples = Tone(200, 0.2f);
            var part = new float[256];
            float biggest = 0, last = 0;
            for (int at = 0; at + 256 <= samples.Length; at += 256)
            {
                Array.Copy(samples, at, part, 0, 256);
                amp.Process(part, 256, With(Knob.Volume, at / 256 % 8 < 4 ? 0.2f : 0.8f));
                foreach (float s in part)
                {
                    if (at > 4096) biggest = MathF.Max(biggest, MathF.Abs(s - last));
                    last = s;
                }
            }
            float loudest = Through(samples, With(Knob.Volume, 0.8f)).Max();
            Assert.Less(biggest, loudest * 0.06f, "a 200 Hz tone moves at most 0.026 of its height in one step");
        }

        [Test]
        public void IsFarFasterThanRealTime()
        {
            float[] samples = Tone(220, 0.3f, 5);
            var amp = new AmpSound(Rate);
            amp.Process(samples, 4800, AmpSettings.Preset(2, 1));
            var watch = System.Diagnostics.Stopwatch.StartNew();
            amp.Process(samples, samples.Length, AmpSettings.Preset(2, 1));
            UnityEngine.Debug.Log($"AMP speed: 1 s of sound takes {watch.Elapsed.TotalMilliseconds / 5:0.0} ms");
            Assert.Less(watch.Elapsed.TotalSeconds, 1.5);
        }

        [Test]
        public void EveryPresetIsAboutEquallyLoud()
        {
            Phrase riff = Phrase.Demo(Rate);
            var plain = new float[riff.Length];
            riff.Read(plain, plain.Length);
            float[] loudness = Enumerable.Range(0, 4).Select(i => MathF.Sqrt(Through(plain, AmpSettings.Preset(i, 0.5f)).Average(s => s * s))).ToArray();
            Assert.Less(loudness.Max() / loudness.Min(), 3f, string.Join(", ", loudness));
        }
    }
}
