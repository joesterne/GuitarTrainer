using System;

namespace GuitarAR.Listening
{
    public readonly struct PitchEstimate
    {
        /// <summary>In hertz, or 0 when no pitch was found.</summary>
        public readonly float Frequency;
        /// <summary>How purely one note is sounding, from 0 to 1. Noise and most chords score low.</summary>
        public readonly float Clarity;

        public PitchEstimate(float frequency, float clarity)
        {
            Frequency = frequency;
            Clarity = clarity;
        }

        public bool Found => Frequency > 0f;
    }

    /// <summary>
    /// Finds the pitch of one note in a short piece of sound with the McLeod pitch method
    /// ("A Smarter Way to Find Pitch", McLeod and Wyvill, 2005). It compares the sound with delayed
    /// copies of itself, so it still finds a low string whose fundamental the microphone barely picks up.
    /// </summary>
    public sealed class PitchDetector
    {
        // The first repeat this close to the best one wins. Lower values risk reporting an octave too
        // high when the fundamental is weak, higher values an octave too low when there is noise.
        const float PeakThreshold = 0.93f;

        readonly int _rate, _minLag, _maxLag;
        readonly float[] _window, _similarity;

        /// <param name="windowSize">Samples per estimate. Should hold at least two periods of the lowest note.</param>
        public PitchDetector(int sampleRate, int windowSize, float lowest = 70f, float highest = 1400f)
        {
            _rate = sampleRate;
            WindowSize = windowSize;
            _minLag = Math.Max(2, (int)(sampleRate / highest));
            _maxLag = Math.Min(windowSize / 2, (int)Math.Ceiling(sampleRate / lowest));
            _window = new float[windowSize];
            _similarity = new float[_maxLag + 2];
        }

        public int WindowSize { get; }

        public PitchEstimate Estimate(float[] samples, int start)
        {
            Compare(samples, start);

            // Skip the part where the sound still matches itself because it was hardly delayed at all.
            int lag = 1;
            while (lag <= _maxLag && _similarity[lag] > 0f) lag++;

            float best = 0f;
            for (int i = Math.Max(lag, _minLag); i <= _maxLag; i++)
                if (IsPeak(i)) best = Math.Max(best, _similarity[i]);
            if (best <= 0f) return default;

            for (int i = Math.Max(lag, _minLag); i <= _maxLag; i++)
            {
                if (!IsPeak(i) || _similarity[i] < best * PeakThreshold) continue;
                return new PitchEstimate((float)(_rate / Refine(i)), Math.Min(1f, _similarity[i]));
            }
            return default;
        }

        void Compare(float[] samples, int start)
        {
            int n = WindowSize;
            float mean = 0f;
            for (int i = 0; i < n; i++) mean += samples[start + i];
            mean /= n;
            double energy = 0.0;
            for (int i = 0; i < n; i++)
            {
                float v = samples[start + i] - mean;
                _window[i] = v;
                energy += v * v;
            }

            // Energy of both overlapping parts, updated as the overlap shrinks.
            double both = 2.0 * energy;
            for (int lag = 0; lag < _similarity.Length; lag++)
            {
                if (lag > 0)
                {
                    float first = _window[lag - 1], last = _window[n - lag];
                    both -= first * first + last * last;
                }
                // Four sums side by side run about three times as fast as one.
                float sum = 0f, sum2 = 0f, sum3 = 0f, sum4 = 0f;
                int at = lag;
                for (; at + 3 < n; at += 4)
                {
                    sum += _window[at] * _window[at - lag];
                    sum2 += _window[at + 1] * _window[at + 1 - lag];
                    sum3 += _window[at + 2] * _window[at + 2 - lag];
                    sum4 += _window[at + 3] * _window[at + 3 - lag];
                }
                for (; at < n; at++) sum += _window[at] * _window[at - lag];
                sum += sum2 + sum3 + sum4;
                _similarity[lag] = both > 1e-9 ? (float)(2.0 * sum / both) : 0f;
            }
        }

        bool IsPeak(int i) => _similarity[i] > 0f && _similarity[i] >= _similarity[i - 1] && _similarity[i] > _similarity[i + 1];

        double PeakPosition(int i)
        {
            double a = _similarity[i - 1], b = _similarity[i], c = _similarity[i + 1];
            double curve = a - 2.0 * b + c;
            return Math.Abs(curve) < 1e-12 ? i : i + 0.5 * (a - c) / curve;
        }

        // A high note repeats every few samples, so one repeat is a coarse ruler. Measuring across
        // several repeats gives cents-level accuracy.
        double Refine(int peak)
        {
            double period = PeakPosition(peak);
            for (int repeats = 2; repeats <= 8; repeats++)
            {
                int near = (int)Math.Round(period * repeats);
                if (near >= _maxLag) break;
                int top = near;
                for (int i = near - 1; i <= near + 1; i++)
                    if (_similarity[i] > _similarity[top]) top = i;
                if (!IsPeak(top) || _similarity[top] < 0.8f * _similarity[peak]) break;
                period = PeakPosition(top) / repeats;
            }
            return period;
        }
    }
}
