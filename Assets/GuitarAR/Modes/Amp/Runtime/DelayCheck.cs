using System;
using System.Collections.Generic;

namespace GuitarAR.Modes.Amp
{
    /// <summary>
    /// Measures the delay that a player would hear: plays short chirps from the speaker and finds them in
    /// what the microphone hears, along exactly the same path as live playing.
    /// </summary>
    public sealed class DelayCheck
    {
        const int Chirps = 6;
        const float First = 0.5f, Every = 0.6f, Longest = 0.55f, ChirpSeconds = 0.015f;

        readonly int _rate;
        readonly float[] _chirp, _heard;
        int _at;
        volatile bool _done;

        public bool Done => _done;

        public DelayCheck(int sampleRate)
        {
            _rate = sampleRate;
            _heard = new float[(int)(sampleRate * (First + Chirps * Every))];
            _chirp = new float[(int)(sampleRate * ChirpSeconds)];
            double phase = 0;
            for (int i = 0; i < _chirp.Length; i++)
            {
                float t = i / (float)_chirp.Length;
                phase += 2 * Math.PI * (1200 + 4300 * t) / sampleRate;
                float window = MathF.Sin(MathF.PI * t);
                _chirp[i] = (float)Math.Sin(phase) * window * window * 0.6f;
            }
        }

        int Start(int chirp) => (int)(_rate * (First + chirp * Every));

        /// <summary>Takes what was heard, and replaces it with what to play.</summary>
        public void Process(float[] samples, int count)
        {
            for (int i = 0; i < count; i++)
            {
                if (_at >= _heard.Length)
                {
                    samples[i] = 0;
                    _done = true;
                    continue;
                }
                _heard[_at] = samples[i];
                samples[i] = 0;
                for (int c = 0; c < Chirps; c++)
                {
                    int into = _at - Start(c);
                    if (into >= 0 && into < _chirp.Length) samples[i] = _chirp[into];
                }
                _at++;
            }
        }

        /// <summary>The delay in milliseconds, or null if the chirps weren't heard clearly. Slow: not for the main thread.</summary>
        public float? Milliseconds()
        {
            var found = new List<float>();
            for (int c = 0; c < Chirps; c++) found.Add(Find(Start(c)));
            found.Sort();
            float middle = (found[Chirps / 2 - 1] + found[Chirps / 2]) / 2;
            // Noise is found at random places. The real thing is at the same place nearly every time.
            int agree = 0;
            foreach (float f in found) if (Math.Abs(f - middle) < 8) agree++;
            return agree >= Chirps - 2 ? middle : (float?)null;
        }

        float Find(int start)
        {
            int lags = Math.Min((int)(_rate * Longest), _heard.Length - start - _chirp.Length), best = 0;
            double most = 0;
            for (int lag = 0; lag < lags; lag++)
            {
                double match = 0, energy = 1e-7;
                for (int i = 0; i < _chirp.Length; i++)
                {
                    float h = _heard[start + lag + i];
                    match += h * _chirp[i];
                    energy += h * h;
                }
                // Loud is not enough: it has to have the shape of the chirp.
                double score = Math.Abs(match) / Math.Sqrt(energy);
                if (score <= most) continue;
                most = score;
                best = lag;
            }
            return best * 1000f / _rate;
        }
    }
}
