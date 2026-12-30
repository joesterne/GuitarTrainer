using System;
using GuitarAR.Listening;

namespace GuitarAR.Tests
{
    /// <summary>
    /// Makes plucked-string sound for tests, with the things that make real guitars hard: overtones that
    /// are slightly sharp and fade at different speeds, a pick click, room noise, and a small
    /// microphone that barely hears the lowest frequencies. It does not imitate a headset's noise suppression.
    /// </summary>
    public sealed class SyntheticGuitar
    {
        public const int Rate = 48000;
        readonly Random _random;
        public readonly float[] Samples;

        public SyntheticGuitar(double seconds, double noise = 0.001, int seed = 1)
        {
            _random = new Random(seed);
            Samples = new float[(int)(seconds * Rate)];
            for (int i = 0; i < Samples.Length; i++) Samples[i] = (float)(noise * (2.0 * _random.NextDouble() - 1.0));
        }

        /// <param name="pitch">MIDI number. A fraction makes it out of tune.</param>
        /// <param name="length">Seconds until a finger stops the string.</param>
        /// <param name="vibratoCents">How far the pitch swings either way, five times a second.</param>
        public SyntheticGuitar Pluck(double time, double pitch, double length = 0.5, double volume = 0.1, double vibratoCents = 0.0)
        {
            double f0 = Pitch.ToFrequency(pitch);
            double swing = vibratoCents * Math.Log(2.0) / 1200.0 / (2.0 * Math.PI * 5.0);
            for (int k = 1; k <= 24 && f0 * k < 9000; k++)
            {
                double f = f0 * k * Math.Sqrt(1.0 + 0.00005 * k * k);
                double microphone = 1.0 / (1.0 + Math.Pow(150.0 / f, 3.0));
                double amplitude = volume * microphone * Math.Abs(Math.Sin(k * Math.PI * 0.18)) / Math.Pow(k, 1.2);
                double fade = 1.2 + 0.5 * k, phase = _random.NextDouble() * 2.0 * Math.PI;
                Add(time, length + 0.03, t => amplitude * Math.Sin(2.0 * Math.PI * f * (t + swing * (1.0 - Math.Cos(10.0 * Math.PI * t))) + phase)
                    * Math.Exp(-fade * t) * Math.Min(1.0, t / 0.002) * Math.Min(1.0, Math.Max(0.0, (length + 0.03 - t) / 0.03)));
            }
            Add(time, 0.008, t => volume * 0.4 * (2.0 * _random.NextDouble() - 1.0) * (1.0 - t / 0.008));
            return this;
        }

        public SyntheticGuitar Click(double time, double frequency, double volume = 0.2)
        {
            Add(time, 0.03, t => volume * Math.Sin(2.0 * Math.PI * frequency * t) * Math.Sin(Math.PI * t / 0.03));
            return this;
        }

        public SyntheticGuitar Knock(double time, double volume = 0.2)
        {
            double last = 0.0;
            Add(time, 0.12, t => last = 0.8 * last + 0.2 * volume * (2.0 * _random.NextDouble() - 1.0) * Math.Exp(-40.0 * t));
            return this;
        }

        void Add(double time, double length, Func<double, double> sound)
        {
            int start = (int)(time * Rate), end = Math.Min(Samples.Length, start + (int)(length * Rate));
            for (int i = start; i < end; i++) Samples[i] += (float)sound((double)(i - start) / Rate);
        }
    }
}
