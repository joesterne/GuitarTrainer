using System;

namespace GuitarAR.Modes.Amp
{
    /// <summary>
    /// Turns the plain sound of a guitar into the sound of an amp: noise gate, two overdriven stages,
    /// tone knobs, speaker, reverb and volume. Runs on the audio thread, so it never allocates.
    /// </summary>
    public sealed class AmpSound
    {
        const int Chunk = 32, Oversampling = 4;

        readonly float _rate;
        AmpSettings _now;
        bool _started;
        Speaker _speaker;

        Filter _rumble, _tight, _blockDc;
        Filter _up1, _up2, _down1, _down2;
        Filter _bass, _middle, _treble;
        Filter _box1, _box2, _box3, _box4, _box5;
        float _gate, _envelope;
        readonly Reverb _reverb;

        public AmpSound(int sampleRate)
        {
            _rate = sampleRate;
            _reverb = new Reverb(sampleRate);
            _rumble.HighPass(_rate, 70, 0.7f);
            _blockDc.HighPass(_rate, 20, 0.7f);
            // Distortion makes new high notes. Working at four times the rate keeps them from folding back as noise.
            float inner = _rate * Oversampling, cutoff = _rate * 0.4f;
            _up1.LowPass(inner, cutoff, 0.541f);
            _up2.LowPass(inner, cutoff, 1.307f);
            _down1.LowPass(inner, cutoff, 0.541f);
            _down2.LowPass(inner, cutoff, 1.307f);
        }

        /// <summary>Changes the samples in place. Knobs glide to where they were turned, so they don't click.</summary>
        public void Process(float[] samples, int count, in AmpSettings wanted)
        {
            for (int from = 0; from < count; from += Chunk)
            {
                Glide(wanted);
                Run(samples, from, Math.Min(Chunk, count - from));
            }
        }

        void Glide(in AmpSettings wanted)
        {
            float part = _started ? 1 - MathF.Exp(-Chunk / (_rate * 0.02f)) : 1;
            for (int i = 0; i < AmpSettings.Knobs; i++)
            {
                var knob = (Knob)i;
                _now[knob] += (wanted[knob] - _now[knob]) * part;
            }
            if (!_started || wanted.speaker != _speaker) FitSpeaker(wanted.speaker);
            _started = true;

            _bass.LowShelf(_rate, 120, (_now.bass - 0.5f) * 28);
            _middle.Peak(_rate, 600, 0.7f, (_now.middle - 0.5f) * 24);
            _treble.HighShelf(_rate, 2400, (_now.treble - 0.5f) * 28);
            // More bass into heavy distortion turns to mud, so less goes in as gain goes up.
            _tight.HighPass(_rate, 40 + 180 * _now.gain, 0.7f);
        }

        void FitSpeaker(Speaker speaker)
        {
            _speaker = speaker;
            switch (speaker)
            {
                case Speaker.Small: // An open box with one speaker
                    _box1.HighPass(_rate, 85, 0.8f);
                    _box2.Peak(_rate, 180, 0.9f, 2.5f);
                    _box3.Peak(_rate, 2700, 1.1f, 4);
                    _box4.LowPass(_rate, 5200, 0.541f);
                    _box5.LowPass(_rate, 5200, 1.307f);
                    break;
                case Speaker.Big: // A closed box with four
                    _box1.HighPass(_rate, 60, 1.1f);
                    _box2.Peak(_rate, 110, 1.0f, 5);
                    _box3.Peak(_rate, 450, 0.8f, -4);
                    _box4.LowPass(_rate, 4000, 0.541f);
                    _box5.LowPass(_rate, 4000, 1.5f);
                    break;
                default:
                    _box1.HighPass(_rate, 50, 0.7f);
                    _box2.Peak(_rate, 1000, 1, 0);
                    _box3.Peak(_rate, 1000, 1, 0);
                    _box4.LowPass(_rate, 15000, 0.541f);
                    _box5.LowPass(_rate, 15000, 1.307f);
                    break;
            }
        }

        void Run(float[] samples, int from, int count)
        {
            float gain = _now.gain;
            // 0 to 50 decibels in, split over two stages.
            float first = MathF.Pow(10, gain * 30 / 20), second = MathF.Pow(10, gain * 20 / 20);
            // Turning up gain should change the character more than the loudness.
            const float typical = 0.12f;
            float level = 0.30f / Shape(Shape(typical * first) * second);
            // High gain also lifts hiss, so the gate closes sooner.
            float threshold = MathF.Pow(10, (-62 + 18 * gain) / 20);
            float release = MathF.Exp(-1 / (_rate * 0.05f)), open = 1 - MathF.Exp(-1 / (_rate * 0.002f)), close = 1 - MathF.Exp(-1 / (_rate * 0.08f));
            float wet = _now.reverb * _now.reverb * 0.6f, volume = _now.volume * _now.volume * 1.6f;
            float bend = 0.18f * gain;

            for (int i = from; i < from + count; i++)
            {
                float x = samples[i];
                if (!(MathF.Abs(x) < 4)) x = 0; // Also catches NaN, which would otherwise stay in the filters for good.
                x = _rumble.Next(x);

                _envelope = MathF.Max(MathF.Abs(x), _envelope * release);
                float target = Math.Clamp((_envelope / threshold - 0.5f) * 2, 0f, 1f);
                _gate += (target - _gate) * (target > _gate ? open : close);
                x = _tight.Next(x * _gate);

                float shaped = 0;
                for (int j = 0; j < Oversampling; j++)
                {
                    float y = _up2.Next(_up1.Next(j == 0 ? x * Oversampling : 0));
                    y = Shape(y * first);
                    // A valve bends one side of the wave sooner than the other.
                    y = Shape((y + bend * y * y) * second);
                    shaped = _down2.Next(_down1.Next(y));
                }
                x = _blockDc.Next(shaped) * level;

                x = _treble.Next(_middle.Next(_bass.Next(x)));
                x = _box5.Next(_box4.Next(_box3.Next(_box2.Next(_box1.Next(x)))));
                x += _reverb.Next(x) * wet;
                // Never harsher or louder than this, whatever the knobs say.
                samples[i] = 0.9f * Shape(x * volume / 0.9f);
            }
        }

        /// <summary>Close to tanh, but much cheaper. Straight when quiet, and never beyond 1.</summary>
        internal static float Shape(float x)
        {
            if (x >= 3) return 1;
            if (x <= -3) return -1;
            float s = x * x;
            return x * (27 + s) / (27 + 9 * s);
        }

        /// <summary>The usual second-order filters, after Robert Bristow-Johnson's cookbook.</summary>
        internal struct Filter
        {
            float _b0, _b1, _b2, _a1, _a2, _z1, _z2;

            public float Next(float x)
            {
                float y = _b0 * x + _z1;
                _z1 = _b1 * x - _a1 * y + _z2;
                _z2 = _b2 * x - _a2 * y;
                // Fading sound becomes numbers so small that some processors slow down.
                if (MathF.Abs(_z1) < 1e-15f) _z1 = 0;
                if (MathF.Abs(_z2) < 1e-15f) _z2 = 0;
                return y;
            }

            void Set(float b0, float b1, float b2, float a0, float a1, float a2)
            {
                _b0 = b0 / a0;
                _b1 = b1 / a0;
                _b2 = b2 / a0;
                _a1 = a1 / a0;
                _a2 = a2 / a0;
            }

            static void Angle(float rate, float frequency, float q, out float cos, out float alpha)
            {
                float w = 2 * MathF.PI * MathF.Min(frequency, rate * 0.45f) / rate;
                cos = MathF.Cos(w);
                alpha = MathF.Sin(w) / (2 * q);
            }

            public void LowPass(float rate, float frequency, float q)
            {
                Angle(rate, frequency, q, out float c, out float a);
                Set((1 - c) / 2, 1 - c, (1 - c) / 2, 1 + a, -2 * c, 1 - a);
            }

            public void HighPass(float rate, float frequency, float q)
            {
                Angle(rate, frequency, q, out float c, out float a);
                Set((1 + c) / 2, -1 - c, (1 + c) / 2, 1 + a, -2 * c, 1 - a);
            }

            public void Peak(float rate, float frequency, float q, float decibels)
            {
                Angle(rate, frequency, q, out float c, out float a);
                float g = MathF.Pow(10, decibels / 40);
                Set(1 + a * g, -2 * c, 1 - a * g, 1 + a / g, -2 * c, 1 - a / g);
            }

            public void LowShelf(float rate, float frequency, float decibels)
            {
                Angle(rate, frequency, 0.707f, out float c, out float a);
                float g = MathF.Pow(10, decibels / 40), r = 2 * MathF.Sqrt(g) * a;
                Set(g * (g + 1 - (g - 1) * c + r), 2 * g * (g - 1 - (g + 1) * c), g * (g + 1 - (g - 1) * c - r),
                    g + 1 + (g - 1) * c + r, -2 * (g - 1 + (g + 1) * c), g + 1 + (g - 1) * c - r);
            }

            public void HighShelf(float rate, float frequency, float decibels)
            {
                Angle(rate, frequency, 0.707f, out float c, out float a);
                float g = MathF.Pow(10, decibels / 40), r = 2 * MathF.Sqrt(g) * a;
                Set(g * (g + 1 + (g - 1) * c + r), -2 * g * (g - 1 + (g + 1) * c), g * (g + 1 + (g - 1) * c - r),
                    g + 1 - (g - 1) * c + r, 2 * (g - 1 - (g + 1) * c), g + 1 - (g - 1) * c - r);
            }
        }

        /// <summary>A small room: echoes that repeat and grow duller, then two stages that blur them together.</summary>
        sealed class Reverb
        {
            readonly float[][] _echoes, _blurs;
            readonly int[] _echoAt, _blurAt;
            readonly float[] _dull;

            public Reverb(int rate)
            {
                _echoes = Lines(rate, 0.0297f, 0.0371f, 0.0411f, 0.0437f, 0.0271f, 0.0343f);
                _blurs = Lines(rate, 0.0050f, 0.0017f);
                _echoAt = new int[_echoes.Length];
                _dull = new float[_echoes.Length];
                _blurAt = new int[_blurs.Length];
            }

            static float[][] Lines(int rate, params float[] seconds) => Array.ConvertAll(seconds, s => new float[(int)(s * rate)]);

            public float Next(float x)
            {
                float sum = 0;
                for (int i = 0; i < _echoes.Length; i++)
                {
                    float[] line = _echoes[i];
                    float y = line[_echoAt[i]];
                    _dull[i] = y * 0.7f + _dull[i] * 0.3f;
                    if (MathF.Abs(_dull[i]) < 1e-15f) _dull[i] = 0;
                    line[_echoAt[i]] = x + _dull[i] * 0.84f;
                    if (++_echoAt[i] == line.Length) _echoAt[i] = 0;
                    sum += y;
                }
                sum *= 0.35f;
                for (int i = 0; i < _blurs.Length; i++)
                {
                    float[] line = _blurs[i];
                    float y = line[_blurAt[i]], kept = sum + y * 0.6f;
                    line[_blurAt[i]] = MathF.Abs(kept) < 1e-15f ? 0 : kept;
                    if (++_blurAt[i] == line.Length) _blurAt[i] = 0;
                    sum = y - kept * 0.6f;
                }
                return sum;
            }
        }
    }
}
