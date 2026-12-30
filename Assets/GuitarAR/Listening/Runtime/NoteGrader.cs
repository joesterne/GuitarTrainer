using System;
using System.Collections.Generic;
using System.Linq;

namespace GuitarAR.Listening
{
    /// <summary>A note that the player is supposed to play.</summary>
    public readonly struct ExpectedNote
    {
        /// <summary>When, in seconds on the same clock as the detected notes.</summary>
        public readonly double Time;
        public readonly int Midi;

        public ExpectedNote(double time, int midi)
        {
            Time = time;
            Midi = midi;
        }
    }

    public enum NoteOutcome
    {
        Correct,
        WrongPitch,
        Missed,
        /// <summary>Not judged, because it is part of a chord and only single notes can be heard so far.</summary>
        Skipped
    }

    public enum NoteTiming { OnTime, Early, Late }

    /// <summary>How the player did on one expected note.</summary>
    public sealed class NoteGrade
    {
        /// <summary>Position in the list that was given to the grader.</summary>
        public int Index { get; internal set; }
        public ExpectedNote Expected { get; internal set; }
        public NoteOutcome Outcome { get; internal set; }
        /// <summary>What was heard. Null when the note was missed or skipped.</summary>
        public DetectedNote Played { get; internal set; }
        /// <summary>Only meaningful when something was played.</summary>
        public NoteTiming Timing { get; internal set; }

        /// <summary>Seconds. Negative is early, positive is late.</summary>
        public double TimingError => Played == null ? 0.0 : Played.Time - Expected.Time;
        /// <summary>How far off the pitch was. 12 or -12 means the right note in another octave.</summary>
        public int SemitonesOff => Played == null ? 0 : Played.Midi - Expected.Midi;
        /// <summary>Tuning error of a correct note, from -50 to 50. Negative is flat.</summary>
        public float CentsOff => Played == null ? 0f : Played.Cents;
    }

    [Serializable]
    public sealed class GradingRules
    {
        /// <summary>A note this many seconds early or late still counts as an attempt at the expected note.</summary>
        public double HitWindow = 0.25;
        /// <summary>Closer than this counts as on time.</summary>
        public double OnTimeWithin = 0.06;
    }

    /// <summary>Totals for one run. Plain fields, so that progress history can save it with JsonUtility.</summary>
    [Serializable]
    public sealed class GradeSummary
    {
        public int Correct, OnTime, WrongPitch, Missed, Skipped, Extra;
        /// <summary>Median timing of correct notes in seconds. Negative means the player rushes.</summary>
        public double TypicalTimingError;
        /// <summary>How uneven the timing is: the median distance from the typical timing, in seconds.</summary>
        public double TimingSpread;
        /// <summary>Median tuning of correct notes, in cents.</summary>
        public float TypicalCentsOff;

        public int Judged => Correct + WrongPitch + Missed;
        public float PitchAccuracy => Judged == 0 ? 0f : (float)Correct / Judged;
        public float TimingAccuracy => Correct == 0 ? 0f : (float)OnTime / Correct;
    }

    /// <summary>
    /// Compares what was heard with what should have been played. Give it the notes, pass on every
    /// detected note with <see cref="Hear"/>, and call <see cref="Advance"/> regularly. For another
    /// tempo, scale the expected times first. For another pass of a loop, make a new grader.
    /// </summary>
    public sealed class NoteGrader
    {
        const double ChordWithin = 0.03;
        const double DetectionDelay = 0.35;        // A note can be reported this long after it was struck.

        readonly GradingRules _rules;
        readonly ExpectedNote[] _expected;
        readonly int[] _order;                     // Indices into _expected, by time.
        readonly NoteGrade[] _grades;
        readonly Dictionary<int, DetectedNote> _wrongAttempts = new Dictionary<int, DetectedNote>();
        int _firstOpen;

        /// <summary>Raised once for each expected note. Correct notes come at once, the rest when their time has passed.</summary>
        public event Action<NoteGrade> Graded;
        /// <summary>Raised for a note that was not asked for.</summary>
        public event Action<DetectedNote> ExtraPlayed;

        public NoteGrader(IEnumerable<ExpectedNote> expected, GradingRules rules = null)
        {
            _rules = rules ?? new GradingRules();
            _expected = expected.ToArray();
            _grades = new NoteGrade[_expected.Length];
            _order = Enumerable.Range(0, _expected.Length).OrderBy(i => _expected[i].Time).ToArray();

            for (int i = 1; i < _order.Length; i++)
            {
                if (_expected[_order[i]].Time - _expected[_order[i - 1]].Time > ChordWithin) continue;
                Skip(_order[i - 1]);
                Skip(_order[i]);
            }
        }

        /// <summary>One entry for each expected note, in the order given. Null until that note is graded.</summary>
        public IReadOnlyList<NoteGrade> Grades => _grades;
        public int ExtraCount { get; private set; }
        public bool IsFinished => _grades.All(g => g != null);

        /// <summary>For practice that waits for the right note, where timing does not matter.</summary>
        public static bool IsRightNote(DetectedNote note, int expectedMidi) => note.Midi == expectedMidi;

        /// <summary>Pass on each note from NoteStarted.</summary>
        public void Hear(DetectedNote note)
        {
            int match = Nearest(note, i => _expected[i].Midi == note.Midi);
            if (match >= 0)
            {
                if (_wrongAttempts.Remove(match, out DetectedNote earlier)) AddExtra(earlier);
                Finish(match, NoteOutcome.Correct, note);
                return;
            }
            // Perhaps a slip that is corrected in a moment, so decide only when this note's time has passed.
            int attempt = Nearest(note, i => !_wrongAttempts.ContainsKey(i));
            if (attempt >= 0) _wrongAttempts[attempt] = note;
            else AddExtra(note);
        }

        /// <summary>Decides about the notes whose time has passed. Call it every frame with the listener's clock.</summary>
        public void Advance(double now)
        {
            for (int i = _firstOpen; i < _order.Length; i++)
            {
                int index = _order[i];
                if (_expected[index].Time + _rules.HitWindow + DetectionDelay > now) return;
                if (_grades[index] == null) Close(index);
                _firstOpen = i + 1;
            }
        }

        /// <summary>Ends the run now. Notes that were not played yet count as missed.</summary>
        public void FinishNow() => Advance(double.PositiveInfinity);

        public GradeSummary Summarise()
        {
            NoteGrade[] done = _grades.Where(g => g != null).ToArray();
            NoteGrade[] correct = done.Where(g => g.Outcome == NoteOutcome.Correct).ToArray();
            double timing = Median(correct.Select(g => g.TimingError));
            return new GradeSummary
            {
                Correct = correct.Length,
                OnTime = correct.Count(g => g.Timing == NoteTiming.OnTime),
                WrongPitch = done.Count(g => g.Outcome == NoteOutcome.WrongPitch),
                Missed = done.Count(g => g.Outcome == NoteOutcome.Missed),
                Skipped = done.Count(g => g.Outcome == NoteOutcome.Skipped),
                Extra = ExtraCount,
                TypicalTimingError = timing,
                TimingSpread = Median(correct.Select(g => Math.Abs(g.TimingError - timing))),
                TypicalCentsOff = (float)Median(correct.Select(g => (double)g.CentsOff))
            };
        }

        int Nearest(DetectedNote note, Func<int, bool> suitable)
        {
            int best = -1;
            double bestDistance = _rules.HitWindow;
            for (int i = _firstOpen; i < _order.Length; i++)
            {
                int index = _order[i];
                double ahead = _expected[index].Time - note.Time;
                if (ahead > _rules.HitWindow) break;
                if (_grades[index] != null || Math.Abs(ahead) > bestDistance || !suitable(index)) continue;
                best = index;
                bestDistance = Math.Abs(ahead);
            }
            return best;
        }

        void Close(int index)
        {
            if (_wrongAttempts.Remove(index, out DetectedNote attempt)) Finish(index, NoteOutcome.WrongPitch, attempt);
            else Finish(index, NoteOutcome.Missed, null);
        }

        void Skip(int index) =>
            _grades[index] = new NoteGrade { Index = index, Expected = _expected[index], Outcome = NoteOutcome.Skipped };

        void Finish(int index, NoteOutcome outcome, DetectedNote played)
        {
            var grade = new NoteGrade { Index = index, Expected = _expected[index], Outcome = outcome, Played = played };
            if (grade.TimingError < -_rules.OnTimeWithin) grade.Timing = NoteTiming.Early;
            else if (grade.TimingError > _rules.OnTimeWithin) grade.Timing = NoteTiming.Late;
            _grades[index] = grade;
            Graded?.Invoke(grade);
        }

        void AddExtra(DetectedNote note)
        {
            ExtraCount++;
            ExtraPlayed?.Invoke(note);
        }

        static double Median(IEnumerable<double> values)
        {
            double[] sorted = values.OrderBy(v => v).ToArray();
            if (sorted.Length == 0) return 0.0;
            int middle = sorted.Length / 2;
            return sorted.Length % 2 == 1 ? sorted[middle] : 0.5 * (sorted[middle - 1] + sorted[middle]);
        }
    }
}
