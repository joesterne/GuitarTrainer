using System;
using System.Collections.Generic;
using System.Linq;
using GuitarAR.Listening;

namespace GuitarAR.Modes.Tuner
{
    /// <summary>
    /// Works out which string is being tuned and how far it is from its note, from the listener's pitch
    /// readings. Steadies them, and remembers the last result of every string.
    /// </summary>
    public sealed class StringTuner
    {
        /// <summary>A string counts as in tune this close to its note, in cents. Most people can't hear 5.</summary>
        public const float InTuneCents = 3f;
        const float NoLongerInTuneCents = 5f;
        const double HoldSeconds = 0.35;
        const double WindowSeconds = 0.25, SettleSeconds = 0.12, SilentAfter = 0.3;
        const float MinClarity = 0.85f, ClarityLoss = 0.04f, PluckDb = 6f;
        const float Jump = 0.7f;                   // Semitones. Pegs turn slowly, so a bigger step is another pluck.
        const double JumpSeconds = 0.06, OvertoneSeconds = 0.25;
        const double SameStringWithin = 15.0;

        public struct Result
        {
            /// <summary>The string has been heard since the tuning was chosen.</summary>
            public bool Heard;
            /// <summary>How far it was from its note when last heard. Negative is too low.</summary>
            public float Cents;
            /// <summary>It stayed at its note for a moment, and hasn't been heard out of tune since.</summary>
            public bool InTune;
        }

        readonly List<(double time, float pitch)> _window = new List<(double, float)>(), _other = new List<(double, float)>();
        readonly Result[] _results = new Result[6];
        Tuning _tuning;
        int _only;
        float _pitch, _clearest, _quietest;
        double _pitchTime = double.NegativeInfinity, _lastArrival;
        bool _arrived;
        double _lastReading = double.NegativeInfinity, _nearSince = double.NaN;

        public StringTuner(Tuning tuning) => Tuning = tuning;

        /// <summary>Changing it forgets all results.</summary>
        public Tuning Tuning
        {
            get => _tuning;
            set
            {
                _tuning = value;
                Array.Clear(_results, 0, _results.Length);
                Forget();
            }
        }

        /// <summary>The string the player chose, or 0 to recognise it by its pitch.</summary>
        public int Only
        {
            get => _only;
            set
            {
                _only = value;
                Forget();
                String = value;
            }
        }

        /// <summary>The string being tuned, where 1 is the thinnest, or 0 when none has been heard yet.</summary>
        public int String { get; private set; }

        /// <summary>Whether that string can be heard right now.</summary>
        public bool Sounding { get; private set; }

        public Result this[int stringNumber] => _results[stringNumber - 1];

        public bool AllInTune => _results.All(r => r.InTune);

        void Forget()
        {
            _window.Clear();
            _other.Clear();
            _nearSince = double.NaN;
            _lastReading = double.NegativeInfinity;
            String = 0;
            Sounding = false;
        }

        public void Hear(PitchReading reading)
        {
            float clarity = reading.Estimate.Clarity;
            if (!reading.Estimate.Found || clarity < MinClarity) return;
            float pitch = Pitch.ToMidi(reading.Estimate.Frequency);
            double now = reading.Time;
            bool afterSilence = now - _lastReading > SilentAfter;
            _lastReading = now;
            if (afterSilence)
            {
                // A new pluck. Its first moments say nothing about the sound before it.
                _window.Clear();
                _other.Clear();
                _nearSince = double.NaN;
            }
            if (afterSilence || reading.Level > _quietest + PluckDb) (_clearest, _quietest) = (0f, reading.Level);
            _quietest = Math.Min(_quietest, reading.Level);
            // As a string fades into the room's noise its pitch seems to wander, so keep the last good value.
            _clearest = Math.Max(_clearest, clarity);
            if (clarity < _clearest - ClarityLoss) return;
            _arrived = true;

            if (_window.Count > 0 && Math.Abs(pitch - Middle(_window)) > Jump)
            {
                if (_other.Count > 0 && Math.Abs(pitch - Middle(_other)) > Jump) _other.Clear();
                _other.Add((now, pitch));
                // As a string fades its overtones can win for a moment, so those need longer to convince.
                float up = pitch - Middle(_window);
                bool overtone = new[] { 12f, 19.02f, 24f }.Any(o => Math.Abs(up - o) < 0.5f);
                if (now - _other[0].time < (overtone ? OvertoneSeconds : JumpSeconds)) return;
                _window.Clear();
                _window.AddRange(_other);
                _nearSince = double.NaN;
            }
            else
            {
                _window.Add((now, pitch));
            }
            _other.Clear();
            _window.RemoveAll(r => now - r.time > WindowSeconds);
            if (now - _window[0].time < SettleSeconds) return;
            Settle(Middle(_window), now);
        }

        void Settle(float pitch, double now)
        {
            // A string that is being wound can pass a neighbour's note. It is still the same string when it
            // carries on from where it was.
            bool same = String != 0 && Math.Abs(pitch - _pitch) < Jump && now - _pitchTime < SameStringWithin;
            int number = _only != 0 ? _only : same ? String : _tuning.NearestString(pitch);
            if (number != String) _nearSince = double.NaN;
            String = number;
            _pitch = pitch;
            _pitchTime = now;
            Sounding = true;

            ref Result result = ref _results[number - 1];
            result.Heard = true;
            result.Cents = (pitch - _tuning.Midi(number)) * 100f;
            float off = Math.Abs(result.Cents);
            if (off > InTuneCents) _nearSince = double.NaN;
            else if (double.IsNaN(_nearSince)) _nearSince = now;
            if (off > NoLongerInTuneCents) result.InTune = false;
            else if (now - _nearSince >= HoldSeconds) result.InTune = true;
        }

        /// <summary>Call every frame, so that silence is noticed.</summary>
        public void Advance(double now)
        {
            // Measured by arrival, because the times of readings are corrected for the microphone's delay.
            if (_arrived) _lastArrival = now;
            else if (now - _lastArrival > SilentAfter) Sounding = false;
            _arrived = false;
        }

        static float Middle(List<(double time, float pitch)> readings)
        {
            float[] sorted = readings.Select(r => r.pitch).OrderBy(p => p).ToArray();
            return sorted[sorted.Length / 2];
        }
    }
}
