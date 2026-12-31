using System;
using System.Collections.Generic;
using UnityEngine;

namespace GuitarAR.Takes
{
    /// <summary>
    /// Collects sound and hands into a <see cref="Take"/>. Both hands are busy with the guitar, so it counts
    /// in first, ends by itself after a silence, and cuts off the reaching for buttons at either end.
    /// Give it everything that arrives, from the moment the player presses the button.
    /// </summary>
    public sealed class TakeRecorder
    {
        public enum Step { WaitingForSound, CountingIn, Recording, Finished }

        public const float CountInSeconds = 3f, EndAfterSilence = 6f, LongestSeconds = 600f;
        const float KeepBefore = 0.5f, KeepAfter = 1f, HandMargin = 0.5f;
        const double Interruption = 0.5;

        readonly HandTrack _hands = new HandTrack();
        readonly List<short[]> _chunks = new List<short[]>();
        int _rate, _count, _inBlock, _loudBlocks;
        int _firstLoud = -1, _lastLoud;
        float _energy, _floor = float.MaxValue, _threshold;
        double _soundStart = double.MaxValue, _handClock = double.MaxValue;

        public Step Now { get; private set; }
        public bool GuitarHeard => _firstLoud >= 0;
        /// <summary>Seconds until recording starts.</summary>
        public float CountIn => _rate == 0 ? CountInSeconds : Mathf.Max(0f, CountInSeconds - (float)_count / _rate);
        /// <summary>Seconds since recording started.</summary>
        public float Seconds => _rate == 0 ? 0f : Mathf.Max(0f, (float)_count / _rate - CountInSeconds);

        int CountInEnd => (int)(CountInSeconds * _rate);

        /// <param name="now">The time on the clock that is also given to <see cref="AddHands"/>.</param>
        public void AddSound(float[] samples, int rate, double now)
        {
            if (Now == Step.Finished || samples.Length == 0) return;
            if (_rate == 0) _rate = rate;
            if (rate != _rate)
            {
                // Another microphone took over. What there is so far is still good.
                Now = Step.Finished;
                return;
            }
            // Sound arrives in uneven lumps, so the promptest one tells best when the first sample was heard.
            double start = now - (double)(_count + samples.Length) / rate;
            if (_count > 0 && start - _soundStart > Interruption)
            {
                // Sound was lost. Silence in its place keeps the rest in step with the hands.
                int missing = (int)Math.Min((start - _soundStart) * rate, LongestSeconds * rate);
                for (int i = 0; i < missing; i++) Append(0f);
            }
            else _soundStart = Math.Min(_soundStart, start);
            foreach (float sample in samples) Append(sample);
        }

        public void AddHands(HandFrame left, HandFrame right, double now)
        {
            if (Now == Step.Finished) return;
            // Frame times are even but on a clock of their own. The smallest difference links the two clocks.
            _handClock = Math.Min(_handClock, now - left.Time);
            _hands.Add(left, right, left.Time);
        }

        void Append(float sample)
        {
            if (Now == Step.Finished) return;
            int at = _count % _rate;
            if (at == 0) _chunks.Add(new short[_rate]);
            _chunks[_chunks.Count - 1][at] = (short)Mathf.RoundToInt(Mathf.Clamp(sample, -1f, 1f) * short.MaxValue);
            _count++;
            _energy += sample * sample;
            int block = _rate / 100;
            if (++_inBlock < block) return;
            Judge(Mathf.Sqrt(_energy / block), block);
            _inBlock = 0;
            _energy = 0f;
        }

        void Judge(float loudness, int block)
        {
            if (_count <= CountInEnd)
            {
                Now = Step.CountingIn;
                // The first half second still has the button press in it.
                if (_count > _rate / 2) _floor = Mathf.Min(_floor, loudness);
                _threshold = Mathf.Clamp(_floor * 4f, 0.003f, 0.05f);
                return;
            }
            Now = Step.Recording;
            if (!GuitarHeard)
            {
                _loudBlocks = loudness > _threshold ? _loudBlocks + 1 : 0;
                if (_loudBlocks >= 2)
                {
                    _firstLoud = _count - 2 * block;
                    _lastLoud = _count;
                }
            }
            else if (loudness > _threshold * 0.7f) _lastLoud = _count;

            bool full = _count - CountInEnd >= LongestSeconds * _rate;
            bool silent = GuitarHeard && _count - _lastLoud > EndAfterSilence * _rate;
            if (full || silent) Now = Step.Finished;
        }

        /// <summary>
        /// Makes the take, or returns null if it ended before the count-in did. Can run on another thread,
        /// once nothing is being added any more.
        /// </summary>
        public Take Finish(Pose home, float soundDelay, DateTime recordedAt)
        {
            Now = Step.Finished;
            if (_rate == 0 || _count <= CountInEnd) return null;
            int from = GuitarHeard ? Math.Max(0, _firstLoud - (int)(KeepBefore * _rate)) : CountInEnd;
            int to = GuitarHeard ? Math.Min(_count, _lastLoud + (int)(KeepAfter * _rate)) : _count;
            var samples = new short[to - from];
            for (int at = from; at < to;)
            {
                int inChunk = at % _rate, length = Math.Min(_rate - inChunk, to - at);
                Array.Copy(_chunks[at / _rate], inChunk, samples, at - from, length);
                at += length;
            }

            _hands.Home = home;
            // The time of the take's first sample on the clock of the hand frames.
            double zero = _soundStart + (double)from / _rate - (_hands.Count > 0 ? _handClock : 0.0);
            double seconds = (double)samples.Length / _rate;
            HandTrack hands = _hands.Slice(zero - HandMargin, zero + seconds + HandMargin, -zero);
            var info = new TakeInfo { RecordedAt = recordedAt, seconds = (float)seconds, soundDelay = soundDelay, guitarHeard = GuitarHeard };
            return new Take(info, samples, _rate, hands);
        }
    }
}
