using System;

namespace GuitarAR.Modes.Amp
{
    /// <summary>A short piece of plain guitar that repeats through the amp while the knobs are turned.</summary>
    public sealed class Phrase
    {
        readonly float[] _samples;
        int _at;

        public int Length => _samples.Length;

        /// <summary>Takes over the samples, brings them to a standard loudness, and smooths the seam.</summary>
        public Phrase(float[] samples, int sampleRate)
        {
            if (samples.Length == 0) throw new ArgumentException("A phrase needs sound.", nameof(samples));
            _samples = samples;
            float peak = 0;
            foreach (float s in samples) peak = MathF.Max(peak, MathF.Abs(s));
            float scale = peak > 0 ? 0.5f / peak : 0;
            int fadeIn = Math.Min(samples.Length / 2, sampleRate / 200), fadeOut = Math.Min(samples.Length / 2, sampleRate / 10);
            for (int i = 0; i < samples.Length; i++)
            {
                float fade = MathF.Min(1, MathF.Min(i / (float)Math.Max(1, fadeIn), (samples.Length - 1 - i) / (float)Math.Max(1, fadeOut)));
                samples[i] *= scale * fade;
            }
        }

        public void Restart() => _at = 0;

        public void Read(float[] into, int count)
        {
            for (int i = 0; i < count; i++)
            {
                into[i] = _samples[_at];
                if (++_at >= _samples.Length) _at = 0;
            }
        }

        /// <summary>A made-up plucked riff, so that the knobs can be tried without playing first.</summary>
        public static Phrase Demo(int sampleRate)
        {
            const float beat = 0.30f;
            var mix = new float[(int)(sampleRate * beat * 17)];
            int[] riff = { 45, 48, 50, 45, 48, 51, 50, 0, 45, 48, 50, 48, 45 };
            for (int i = 0; i < riff.Length - 1; i++) if (riff[i] > 0) Pluck(mix, sampleRate, i * beat, beat * 1.1f, riff[i], i + 1);
            int last = riff.Length - 1;
            foreach (int pitch in new[] { 45, 52, 57 }) Pluck(mix, sampleRate, last * beat, beat * 4, pitch, pitch);
            return new Phrase(mix, sampleRate);
        }

        /// <summary>A plucked string after Karplus and Strong: noise that runs round a loop and grows duller.</summary>
        internal static void Pluck(float[] mix, int rate, float at, float seconds, int pitch, int seed)
        {
            // The averaging below adds half a sample to every round.
            double period = rate / (440 * Math.Pow(2, (pitch - 69) / 12.0)) - 0.5;
            int whole = (int)period;
            float rest = (float)(period - whole);
            var line = new float[whole + 1];
            var random = new Random(seed);
            float smooth = 0;
            for (int i = 0; i < line.Length; i++) line[i] = smooth += ((float)random.NextDouble() * 2 - 1 - smooth) * 0.5f;
            int from = (int)(at * rate), count = Math.Min((int)(seconds * rate), mix.Length - from), write = 0;
            float before = 0;
            for (int i = 0; i < count; i++)
            {
                // The line holds one more sample than the whole period, so the next slot is the newest needed.
                float older = line[write], newer = line[(write + 1) % line.Length];
                float y = newer + (older - newer) * rest;
                line[write] = (y + before) * 0.5f * 0.998f;
                before = y;
                write = (write + 1) % line.Length;
                mix[from + i] += y * MathF.Min(1, (count - i) / (rate * 0.02f));
            }
        }
    }

    /// <summary>
    /// Records a phrase without needing a free hand: it begins at the first note and ends after a
    /// silence. Runs on the audio thread and never allocates there.
    /// </summary>
    public sealed class PhraseRecorder
    {
        public enum Step { GettingReady, Waiting, Playing, Done, NothingHeard }

        public const float SettleSeconds = 1f, QuietSeconds = 2f, LongestSeconds = 30f, PatienceSeconds = 20f;
        const float ShortestSeconds = 0.25f;

        readonly int _rate, _block;
        readonly float[] _samples;
        int _count, _inBlock, _loudBlocks, _firstLoud, _lastLoud, _heard;
        float _energy, _floor = float.MaxValue, _threshold;
        volatile Step _step;
        volatile bool _finish;

        public Step Now => _step;
        public float Seconds => Math.Max(0, _count - _firstLoud) / (float)_rate;

        public PhraseRecorder(int sampleRate)
        {
            _rate = sampleRate;
            _block = sampleRate / 100;
            _samples = new float[(int)(sampleRate * (LongestSeconds + 0.2f))];
        }

        /// <summary>Ends the phrase now instead of after a silence.</summary>
        public void Finish() => _finish = true;

        public void Process(float[] samples, int count)
        {
            for (int i = 0; i < count && _step < Step.Done; i++)
            {
                float s = samples[i];
                if (_count < _samples.Length) _samples[_count++] = s;
                _energy += s * s;
                if (++_inBlock < _block) continue;
                float loudness = MathF.Sqrt(_energy / _block);
                _inBlock = 0;
                _energy = 0;
                Next(loudness);
            }
        }

        void Next(float loudness)
        {
            _heard += _block;
            switch (_step)
            {
                case Step.GettingReady:
                    // The hand that pressed the button is still on its way back. Then listen to the room.
                    _count = 0;
                    if (_heard > _rate * SettleSeconds / 2) _floor = MathF.Min(_floor, loudness);
                    if (_heard < _rate * SettleSeconds) return;
                    _threshold = Math.Clamp(_floor * 4, 0.003f, 0.05f);
                    _heard = 0;
                    _step = Step.Waiting;
                    return;

                case Step.Waiting:
                    _loudBlocks = loudness > _threshold ? _loudBlocks + 1 : 0;
                    if (_loudBlocks >= 2)
                    {
                        // Keep a little from before, or the pick's attack would be cut off.
                        _firstLoud = Math.Max(0, _count - _block * 6);
                        _lastLoud = _count;
                        _step = Step.Playing;
                    }
                    else if (_finish || _heard > _rate * PatienceSeconds) _step = Step.NothingHeard;
                    else if (_loudBlocks == 0) KeepOnly(_block * 6);
                    return;

                case Step.Playing:
                    if (loudness > _threshold * 0.7f) _lastLoud = _count;
                    bool full = _count >= _rate * LongestSeconds, quiet = _count - _lastLoud > _rate * QuietSeconds;
                    if (!full && !quiet && !_finish) return;
                    if (_lastLoud - _firstLoud < _rate * ShortestSeconds && !full)
                    {
                        // A knock on the guitar is not a phrase.
                        _loudBlocks = 0;
                        _count = 0;
                        if (_finish) _step = Step.NothingHeard;
                        else _step = Step.Waiting;
                        return;
                    }
                    _step = Step.Done;
                    return;
            }
        }

        void KeepOnly(int newest)
        {
            if (_count <= newest) return;
            Array.Copy(_samples, _count - newest, _samples, 0, newest);
            _count = newest;
        }

        /// <summary>The recorded phrase, without the silence after it. Only once <see cref="Now"/> is Done.</summary>
        public Phrase Take()
        {
            if (_step != Step.Done) throw new InvalidOperationException("The phrase isn't finished.");
            int end = Math.Min(_count, _lastLoud + _rate / 2);
            var samples = new float[end - _firstLoud];
            Array.Copy(_samples, _firstLoud, samples, 0, samples.Length);
            return new Phrase(samples, _rate);
        }
    }
}
