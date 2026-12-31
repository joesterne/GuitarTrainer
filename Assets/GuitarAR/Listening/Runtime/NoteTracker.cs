using System;

namespace GuitarAR.Listening
{
    /// <summary>
    /// Turns a stream of sound into single notes: when each string was struck, at which pitch, and for
    /// how long. Has no knowledge of Unity or the microphone, so recordings can be fed through it too.
    /// </summary>
    public sealed class NoteTracker
    {
        const int WorkingRate = 24000;
        const float BlockSeconds = 0.005f, WindowSeconds = 0.0427f;
        const float CutoffHertz = 3000f;           // Above guitar fundamentals, and below our metronome's click.
        const int FilterTaps = 95;
        const int History = 16;                    // Blocks of loudness kept, 80 ms.
        const float RiseDb = 7f;
        const float NoveltyRiseDb = 10f, NoveltyWithinDb = 15f;
        const int PeriodNudges = 4;
        const float QuietestDb = -62f, AboveNoiseDb = 9f, FadeDb = 5f;
        const float MinClarity = 0.8f;
        const float SamePitch = 0.35f, NewPitch = 0.8f;
        const double DeadTime = 0.06, GiveUpAfter = 0.25;
        const int AgreeAfterAttack = 3, AgreeWithoutAttack = 5, LostAfter = 12;

        readonly float[] _taps = new float[FilterTaps];
        readonly float[] _input = new float[FilterTaps];
        readonly float[] _sound = new float[8192];
        readonly float[] _level = new float[History], _novelty = new float[History];
        readonly float[] _recent = new float[AgreeWithoutAttack];
        readonly float _lowest;
        PitchDetector _detector;
        int _sourceRate, _step, _rate, _block;
        int _inputAt, _skip, _count, _sinceBlock, _blocks;
        long _processed;                           // Samples at the working rate since Reset.
        float _pitchNow, _noise, _latestLevel;
        int _agreeing, _lost;
        double _attack, _lastAttack, _agreeingSince;
        bool _waiting, _gotLouder;
        DetectedNote _note;

        /// <summary>A note's pitch is now certain, about 70 ms after it was struck.</summary>
        public event Action<DetectedNote> NoteStarted;
        /// <summary>The same object as in NoteStarted, now with its duration.</summary>
        public event Action<DetectedNote> NoteEnded;
        public event Action<PitchReading> PitchRead;

        /// <summary>Added to every time that is reported, to translate from stream time to another clock.</summary>
        public double TimeOffset { get; set; }

        /// <summary>The frequency of A4, for players who tune to something other than 440.</summary>
        public double ConcertA { get; set; } = 440.0;

        /// <summary>Loudness right now, in decibels below full scale.</summary>
        public float Level => _latestLevel;

        /// <summary>The room's background loudness, in decibels below full scale.</summary>
        public float NoiseLevel => _noise;

        /// <summary>The note sounding now, or null.</summary>
        public DetectedNote Current => _note;

        /// <param name="lowest">
        /// The lowest pitch to listen for, in hertz. The default is just below a low D. Going lower takes more work.
        /// </param>
        public NoteTracker(float lowest = 70f)
        {
            _lowest = lowest;
            Reset();
        }

        /// <summary>Forgets everything, for example after the microphone was interrupted.</summary>
        public void Reset()
        {
            EndNote(StreamTime);
            Array.Clear(_input, 0, _input.Length);
            for (int i = 0; i < History; i++) _level[i] = _novelty[i] = -100f;
            _inputAt = _skip = _count = _sinceBlock = _blocks = _agreeing = _lost = 0;
            _processed = 0;
            _noise = -60f;
            _latestLevel = -100f;
            _lastAttack = -1.0;
            _waiting = false;
        }

        double StreamTime => _rate == 0 ? 0.0 : (double)_processed / _rate;

        public void Process(float[] samples, int sampleRate) => Process(samples, samples.Length, sampleRate);

        public void Process(float[] samples, int count, int sampleRate)
        {
            if (sampleRate != _sourceRate) Configure(sampleRate);
            for (int i = 0; i < count; i++)
            {
                _input[_inputAt] = samples[i];
                _inputAt = (_inputAt + 1) % FilterTaps;
                if (++_skip < _step) continue;
                _skip = 0;
                Append(Filter());
            }
        }

        void Configure(int sampleRate)
        {
            Reset();
            _sourceRate = sampleRate;
            _step = Math.Max(1, (int)Math.Round(sampleRate / (double)WorkingRate));
            _rate = sampleRate / _step;
            _block = (int)Math.Round(_rate * BlockSeconds);
            _detector = new PitchDetector(_rate, (int)(_rate * WindowSeconds), _lowest);

            // Low-pass filter: a sinc shaped by a Blackman window.
            double cutoff = Math.Min(CutoffHertz, _rate * 0.45) / sampleRate, sum = 0.0;
            for (int i = 0; i < FilterTaps; i++)
            {
                double x = i - (FilterTaps - 1) / 2.0, turn = 2.0 * Math.PI * i / (FilterTaps - 1);
                double sinc = x == 0.0 ? 2.0 * cutoff : Math.Sin(2.0 * Math.PI * cutoff * x) / (Math.PI * x);
                double tap = sinc * (0.42 - 0.5 * Math.Cos(turn) + 0.08 * Math.Cos(2.0 * turn));
                _taps[i] = (float)tap;
                sum += tap;
            }
            for (int i = 0; i < FilterTaps; i++) _taps[i] /= (float)sum;
        }

        float Filter()
        {
            float sum = 0f;
            int at = _inputAt;
            for (int i = 0; i < FilterTaps; i++)
            {
                sum += _taps[i] * _input[at];
                if (++at == FilterTaps) at = 0;
            }
            return sum;
        }

        void Append(float value)
        {
            if (_count == _sound.Length)
            {
                int keep = _detector.WindowSize + _block;
                Array.Copy(_sound, _count - keep, _sound, 0, keep);
                _count = keep;
            }
            _sound[_count++] = value;
            _processed++;
            if (++_sinceBlock < _block) return;
            _sinceBlock = 0;
            EndOfBlock();
        }

        void EndOfBlock()
        {
            MeasureLoudness();
            double now = StreamTime - (FilterTaps - 1) / 2.0 / _sourceRate;
            // A note may fade a little below the level that is needed to start one.
            float needed = Math.Max(QuietestDb, _noise + AboveNoiseDb) - (_note != null ? FadeDb : 0f);
            bool loudEnough = _latestLevel > needed;

            if (loudEnough && _blocks > 2 && now - _lastAttack > DeadTime) LookForAttack(now);

            // Every second block, so a new pitch estimate each 10 ms.
            if ((_blocks & 1) != 0 || _processed < _detector.WindowSize) return;
            if (!loudEnough)
            {
                EndNote(now);
                _agreeing = 0;
                _waiting = false;
                return;
            }

            double windowStart = now - (double)_detector.WindowSize / _rate;
            PitchEstimate estimate = _detector.Estimate(_sound, _count - _detector.WindowSize);
            PitchRead?.Invoke(new PitchReading(now + TimeOffset, estimate, _latestLevel));

            // While the window still contains sound from before the attack, it would mix two notes.
            if (_waiting && windowStart < _attack - BlockSeconds) return;
            Follow(estimate, windowStart, now);
        }

        void MeasureLoudness()
        {
            double energy = 1e-12;
            for (int i = _count - _block; i < _count; i++) energy += _sound[i] * _sound[i];
            Array.Copy(_level, 0, _level, 1, History - 1);
            Array.Copy(_novelty, 0, _novelty, 1, History - 1);
            _level[0] = Decibels(energy / _block);
            _novelty[0] = _note == null ? _level[0] : Decibels(Novelty() / _block);
            _latestLevel = Mean(_level, 0, 3);
            _blocks++;

            // The noise estimate drops quickly and rises slowly, so a held note does not become "noise".
            if (_latestLevel < _noise) _noise += (_latestLevel - _noise) * 0.1f;
            else _noise += BlockSeconds;
            _noise = Math.Min(-35f, Math.Max(-80f, _noise));
        }

        /// <summary>
        /// Energy in the newest block that the sound one period earlier does not explain. A ringing
        /// string repeats itself, and striking it breaks the pattern even when it gets no louder.
        /// </summary>
        double Novelty()
        {
            double period = _rate / Pitch.ToFrequency(_pitchNow, ConcertA), least = double.MaxValue;
            // Vibrato and bends move the period a little between pitch estimates, so try a few.
            for (int nudge = -PeriodNudges; nudge <= PeriodNudges; nudge++)
            {
                double lag = period * (1.0 + nudge * 0.006);
                int whole = (int)lag;
                float part = (float)(lag - whole);
                double sum = 1e-12;
                for (int i = _count - _block; i < _count; i++)
                {
                    float surprise = _sound[i] - (_sound[i - whole] * (1f - part) + _sound[i - whole - 1] * part);
                    sum += surprise * surprise;
                }
                least = Math.Min(least, sum);
            }
            return least;
        }

        void LookForAttack(double now)
        {
            const int before = 3;
            // Compare with the quietest moment just before, but never with the time before the previous
            // attack, or that attack would be found twice.
            int since = (int)((now - _lastAttack) / BlockSeconds) - 4;
            int oldest = Math.Min(History - 3, _lastAttack < 0.0 ? History : since);
            if (oldest < before) return;
            float level = Quietest(_level, before, oldest), novelty = Quietest(_novelty, before, oldest);
            bool louder = Mean(_level, 0, 2) > level + RiseDb;
            // Striking a string that still rings hardly makes it louder, but it does break the repeating wave.
            float change = Mean(_novelty, 0, 2);
            bool broken = _note != null && change > novelty + NoveltyRiseDb && change > _latestLevel - NoveltyWithinDb;
            if (!louder && !broken) return;

            int first = 0;
            while (first < before && (louder ? _level[first + 1] > level + RiseDb * 0.5f
                                             : _novelty[first + 1] > novelty + NoveltyRiseDb * 0.5f)) first++;
            _attack = _lastAttack = now - (first + 1) * BlockSeconds;
            _gotLouder = louder;
            _waiting = true;
            _agreeing = 0;
        }

        void Follow(PitchEstimate estimate, double windowStart, double now)
        {
            if (_waiting && now - _attack > GiveUpAfter)
            {
                // A knock, a muted string or a chord: nothing with a single pitch followed.
                _waiting = false;
                EndNote(_attack);
            }
            if (!estimate.Found || estimate.Clarity < MinClarity)
            {
                _agreeing = 0;
                if (++_lost >= LostAfter && !_waiting) EndNote(now);
                return;
            }
            _lost = 0;

            float pitch = Pitch.ToMidi(estimate.Frequency, ConcertA);
            if (_note != null && Math.Abs(pitch - _note.Pitch) < NewPitch) _pitchNow = pitch;
            if (_agreeing > 0 && Math.Abs(pitch - _recent[0]) > SamePitch) _agreeing = 0;
            if (_agreeing == 0) _agreeingSince = windowStart + 0.5 * (now - windowStart);
            Array.Copy(_recent, 0, _recent, 1, _recent.Length - 1);
            _recent[0] = pitch;
            _agreeing++;

            if (_waiting)
            {
                if (_agreeing < AgreeAfterAttack) return;
                float settled = Median(AgreeAfterAttack);
                StartNote(_attack, settled, estimate.Clarity, _gotLouder || _note == null || !IsNewPitch(settled));
            }
            else if (_agreeing >= AgreeWithoutAttack && (_note == null || IsNewPitch(pitch)))
            {
                StartNote(_agreeingSince, Median(AgreeWithoutAttack), estimate.Clarity, false);
            }
        }

        bool IsNewPitch(float pitch)
        {
            float change = Math.Abs(pitch - _note.Pitch);
            if (change < NewPitch) return false;
            // As a string fades, its overtones can briefly win. That is not a new note.
            foreach (float overtone in new[] { 12f, 19.02f, 24f })
                if (Math.Abs(change - overtone) < 0.5f) return false;
            return true;
        }

        void StartNote(double time, float pitch, float clarity, bool plucked)
        {
            EndNote(time);
            _waiting = false;
            _note = new DetectedNote
            {
                Time = time + TimeOffset, Pitch = pitch, Clarity = clarity, Level = _latestLevel, Plucked = plucked
            };
            _pitchNow = pitch;
            NoteStarted?.Invoke(_note);
        }

        void EndNote(double time)
        {
            if (_note == null) return;
            DetectedNote note = _note;
            _note = null;
            note.Duration = Math.Max(0.0, time + TimeOffset - note.Time);
            NoteEnded?.Invoke(note);
        }

        float Median(int count)
        {
            var sorted = new float[count];
            Array.Copy(_recent, sorted, count);
            Array.Sort(sorted);
            return sorted[count / 2];
        }

        static float Decibels(double power) => (float)(10.0 * Math.Log10(power));

        // The lowest average over three blocks, which is long enough to even out a low string's own pulse.
        static float Quietest(float[] values, int from, int to)
        {
            float lowest = float.MaxValue;
            for (int i = from; i <= to; i++) lowest = Math.Min(lowest, Mean(values, i, 3));
            return lowest;
        }

        static float Mean(float[] values, int from, int count)
        {
            float sum = 0f;
            for (int i = from; i < from + count; i++) sum += values[i];
            return sum / count;
        }
    }
}
