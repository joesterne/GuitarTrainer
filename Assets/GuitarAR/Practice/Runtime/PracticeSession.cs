using System;
using System.Collections.Generic;
using System.Linq;
using GuitarAR.Listening;

namespace GuitarAR.Practice
{
    /// <summary>How one time through the section went. Meant to be kept by progress history.</summary>
    [Serializable]
    public sealed class PassResult
    {
        /// <summary>Indices into PlayedSong.Bars. FirstBar is where this pass really started.</summary>
        public int FirstBar, LastBar;
        public double Speed;
        /// <summary>
        /// The music waited for each note. Correct then means right at the first try, WrongPitch means
        /// after other notes, and timing is not judged.
        /// </summary>
        public bool Waited;
        public GradeSummary Grade;
    }

    /// <summary>
    /// One press of play: moves through the section, compares what is heard with what is written, and in
    /// wait mode holds the music until the right note comes. It knows nothing about Unity, and all times
    /// are on <see cref="GuitarListener.Now"/>.
    /// </summary>
    public sealed class PracticeSession
    {
        /// <summary>Playing this much too early or late still counts as playing in time, so the music isn't moved.</summary>
        const double Early = 0.25, Late = 0.15;
        const double SameAttack = 0.06;
        /// <summary>A lower string can ring this long and hide the note an octave above it.</summary>
        const double Ringing = 4;
        /// <summary>By then the grader has decided about the last note.</summary>
        const double GradedAfter = 0.65;

        sealed class Pass
        {
            public int Number;
            public ExpectedNote[] Expected;
            public int[] StepOf;
            public NoteGrader Grader;
        }

        readonly List<Pass> _passes = new List<Pass>();
        readonly Dictionary<int, double> _heard = new Dictionary<int, double>();
        readonly IReadOnlyList<Step> _steps;
        readonly bool _canWait;
        GradeSummary _waited = new GradeSummary();
        int _passesMade, _next, _firstBar;
        int _mistakes;
        double _lastAccepted;

        public PracticeSession(PracticeSection section, bool loop, double speed, bool wait)
        {
            Transport = new SongTransport(section, loop, speed);
            _steps = section.Steps;
            Waits = wait;
            _canWait = wait && _steps.Any(s => s.Kind != StepKind.Unjudged);
        }

        public SongTransport Transport { get; }
        public bool Waits { get; }
        /// <summary>The section was played to its end and everything is graded. Never true when looping.</summary>
        public bool IsFinished { get; private set; }
        /// <summary>The last wrong note since the music began to wait for this one. Null if there was none.</summary>
        public DetectedNote LastMistake { get; private set; }

        /// <summary>A step was judged: how many times round, its index in the section, and how it went.</summary>
        public event Action<int, int, NoteOutcome> StepJudged;
        public event Action<PassResult> PassFinished;

        public void Start(double now, int bar, double ready = 0)
        {
            Transport.Start(now, bar, ready);
            _firstBar = bar;
            _next = 0;
            while (_next < _steps.Count && _steps[_next].At < Transport.StartedAt - 1e-6) _next++;
            _lastAccepted = double.NegativeInfinity;
            if (_canWait) HoldAtNext();
            else AddPass();
        }

        double PositionOf(int step) => step / _steps.Count * Transport.Section.Length + _steps[step % _steps.Count].At;
        bool Exists(int step) => _steps.Count > 0 && (Transport.Loop || step < _steps.Count);

        /// <summary>The step to play next, or the one being played right now. Null after the last one.</summary>
        public Step Upcoming(double now)
        {
            if (_canWait) return Exists(_next) ? _steps[_next % _steps.Count] : null;
            if (_steps.Count == 0) return null;
            double position = Transport.Position(now) - 0.1 * Transport.Speed;
            int pass = Transport.PassOf(position);
            double inPass = Math.Max(Transport.StartedAt, position) - pass * Transport.Section.Length;
            foreach (Step step in _steps)
                if (step.At >= inPass - 1e-6) return step;
            return Transport.Loop ? _steps[0] : null;
        }

        /// <summary>Call every frame.</summary>
        public void Advance(double now)
        {
            if (!Transport.IsRunning || IsFinished) return;
            if (_canWait)
            {
                if (!Transport.IsAtEnd(now)) return;
                FinishWaitedPass();
                IsFinished = true;
                return;
            }

            // The next time round starts being graded a little early, because its first note may be too.
            if (Transport.Loop && now > Transport.TimeOf(_passesMade * Transport.Section.Length) - Early * 1.2) AddPass();
            for (int i = 0; i < _passes.Count; i++)
            {
                Pass pass = _passes[i];
                pass.Grader.Advance(now);
                if (now < Transport.TimeOf((pass.Number + 1) * Transport.Section.Length) + GradedAfter) continue;
                pass.Grader.FinishNow();
                _passes.RemoveAt(i--);
                Report(pass.Number, pass.Grader.Summarise());
            }
            if (!Transport.Loop && _passes.Count == 0) IsFinished = true;
        }

        void AddPass()
        {
            int number = _passesMade++;
            double start = number * Transport.Section.Length, from = number == 0 ? Transport.StartedAt - 1e-6 : 0;
            var expected = new List<ExpectedNote>();
            var stepOf = new List<int>();
            for (int i = 0; i < _steps.Count; i++)
            {
                Step step = _steps[i];
                if (step.Kind == StepKind.Unjudged || step.At < from) continue;
                // The grader skips notes that are expected together, which is what it should do with a chord.
                foreach (int pitch in Pitches(step))
                {
                    expected.Add(new ExpectedNote(Transport.TimeOf(start + step.At), pitch));
                    stepOf.Add(i);
                }
            }
            var pass = new Pass { Number = number, Expected = expected.ToArray(), StepOf = stepOf.ToArray(), Grader = new NoteGrader(expected) };
            pass.Grader.Graded += grade => StepJudged?.Invoke(number, pass.StepOf[grade.Index], grade.Outcome);
            _passes.Add(pass);
        }

        static IEnumerable<int> Pitches(Step step) =>
            step.Notes.Where(n => (n.Techniques & Songs.Technique.Dead) == 0).Select(n => n.Pitch).Distinct();

        void Report(int pass, GradeSummary grade) => PassFinished?.Invoke(new PassResult
        {
            FirstBar = pass == 0 ? _firstBar : Transport.Section.FirstBar, LastBar = Transport.Section.LastBar,
            Speed = Transport.Speed, Waited = _canWait, Grade = grade
        });

        /// <summary>Pass on every note from the listener.</summary>
        public void Hear(DetectedNote note)
        {
            if (!Transport.IsRunning || IsFinished) return;
            if (_canWait) HearWhileWaiting(note);
            else if (_passes.Count > 0) PassFor(note).Grader.Hear(note);
        }

        /// <summary>Around the end of a loop, a note can belong to the time round that ends or the one that starts.</summary>
        Pass PassFor(DetectedNote note)
        {
            Pass best = null;
            double bestDistance = Early;
            foreach (Pass pass in _passes)
                for (int i = 0; i < pass.Expected.Length; i++)
                {
                    double distance = Math.Abs(pass.Expected[i].Time - note.Time);
                    if (distance > bestDistance || pass.Grader.Grades[i] != null || pass.Expected[i].Midi != note.Midi) continue;
                    best = pass;
                    bestDistance = distance;
                }
            return best ?? _passes.LastOrDefault(p => note.Time >= Transport.TimeOf(p.Number * Transport.Section.Length)) ?? _passes[0];
        }

        // ---- Waiting ----

        /// <summary>Pass on every strum too. Chords can't be recognised yet, so in wait mode any strum will do for one.</summary>
        public void HearStrum(double time)
        {
            if (Transport.IsRunning && !IsFinished && _canWait && Exists(_next) && _steps[_next % _steps.Count].Kind == StepKind.Chord && InTurn(time))
                Accept(time, NoteOutcome.Skipped);
        }

        bool InTurn(double time) => time > _lastAccepted + SameAttack && time >= Transport.TimeOf(PositionOf(_next)) - LeadIn();

        /// <summary>
        /// Players may run ahead, but nothing counts during the count-in, except the first note itself.
        /// </summary>
        double LeadIn() => double.IsNegativeInfinity(_lastAccepted) ? Early : double.PositiveInfinity;

        void HearWhileWaiting(DetectedNote note)
        {
            bool rang = _heard.TryGetValue(note.Midi, out double before) && note.Time - before < Ringing;
            _heard[note.Midi] = note.Time;
            if (!Exists(_next) || !InTurn(note.Time)) return;
            Step step = _steps[_next % _steps.Count];
            if (step.Kind == StepKind.Chord)
            {
                if (note.Plucked) Accept(note.Time, NoteOutcome.Skipped);
                return;
            }
            int wanted = Pitches(step).First();
            // The listener takes a note for the ringing string an octave or two below. Being stuck on a note
            // that was played right is worse than sometimes letting the lower one pass.
            bool hidden = rang && note.Plucked && (wanted - note.Midi == 12 || wanted - note.Midi == 24);
            if (NoteGrader.IsRightNote(note, wanted) || hidden)
            {
                Accept(note.Time, _mistakes == 0 ? NoteOutcome.Correct : NoteOutcome.WrongPitch);
                return;
            }
            // Slides, bends and ringing strings change the pitch without being an attempt.
            if (!note.Plucked || note.Time < Transport.TimeOf(PositionOf(_next)) - Early) return;
            _mistakes++;
            _waited.Extra++;
            LastMistake = note;
        }

        /// <summary>Moves on without the right note.</summary>
        public void Skip(double now)
        {
            if (Transport.IsHeld(now)) Accept(now, NoteOutcome.Missed);
        }

        void Accept(double time, NoteOutcome outcome)
        {
            double position = PositionOf(_next), due = Transport.TimeOf(position);
            int step = _next;
            _lastAccepted = time;
            if (outcome == NoteOutcome.Correct) _waited.Correct++;
            else if (outcome == NoteOutcome.WrongPitch) _waited.WrongPitch++;
            else if (outcome == NoteOutcome.Missed) _waited.Missed++;
            else _waited.Skipped++;
            _mistakes = 0;
            LastMistake = null;

            _next++;
            HoldAtNext();
            // The music picks up from when the string was struck, not from when the app was sure of it.
            if (time > due + Late || time < due - Early) Transport.MoveTo(position, time);

            int pass = step / _steps.Count;
            StepJudged?.Invoke(pass, step % _steps.Count, outcome);
            if (Transport.Loop && _next / _steps.Count > pass) FinishWaitedPass();
        }

        void HoldAtNext()
        {
            while (Exists(_next) && _steps[_next % _steps.Count].Kind == StepKind.Unjudged) _next++;
            Transport.Hold = Exists(_next) ? PositionOf(_next) : double.PositiveInfinity;
        }

        void FinishWaitedPass()
        {
            GradeSummary done = _waited;
            _waited = new GradeSummary();
            Report(_passesMade++, done);
        }
    }
}
