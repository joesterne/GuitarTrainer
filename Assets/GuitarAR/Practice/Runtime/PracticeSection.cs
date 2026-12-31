using System;
using System.Collections.Generic;
using System.Linq;
using GuitarAR.Songs;

namespace GuitarAR.Practice
{
    public enum Accent { Beat, Group, Bar }

    public readonly struct Click
    {
        public Click(double at, Accent accent)
        {
            At = at;
            Accent = accent;
        }

        /// <summary>Seconds at the written tempo, from the start of the section.</summary>
        public double At { get; }
        public Accent Accent { get; }
    }

    public enum StepKind
    {
        /// <summary>One note, which can be checked by ear.</summary>
        Single,
        /// <summary>Several notes at once. The app can only hear that something was strummed.</summary>
        Chord,
        /// <summary>Muted notes, which have no pitch to check.</summary>
        Unjudged
    }

    /// <summary>Everything the player has to strike at one moment.</summary>
    public sealed class Step
    {
        /// <summary>Seconds at the written tempo, from the start of the section.</summary>
        public double At { get; internal set; }
        public StepKind Kind { get; internal set; }
        public IReadOnlyList<Note> Notes { get; internal set; }
    }

    /// <summary>
    /// A run of bars to practise, with what is struck and where the beats fall. It never changes, so for
    /// other bars make a new one. Times are at the written tempo: the transport deals with speed.
    /// </summary>
    public sealed class PracticeSection
    {
        /// <summary>Notes this close together are meant to sound together. Played MIDI files are never exact.</summary>
        const double TogetherWithin = 0.03;

        readonly double _start;

        /// <param name="firstBar">Index into <see cref="PlayedSong.Bars"/>, so repeats count as bars of their own.</param>
        /// <param name="part">What the player plays. Null for the beats alone.</param>
        public PracticeSection(PlayedSong song, Part part, int firstBar, int lastBar)
        {
            if (firstBar < 0 || lastBar < firstBar || lastBar >= song.Bars.Count) throw new ArgumentOutOfRangeException(nameof(lastBar));
            Song = song;
            FirstBar = firstBar;
            LastBar = lastBar;
            _start = song.Bars[firstBar].Seconds;
            PlayedBar last = song.Bars[lastBar];
            Length = last.Seconds + last.Duration - _start;
            Clicks = Enumerable.Range(firstBar, lastBar - firstBar + 1).SelectMany(BarClicks).ToArray();
            Steps = part == null ? Array.Empty<Step>() : MakeSteps(song.Notes(part)).ToArray();
        }

        public PlayedSong Song { get; }
        public int FirstBar { get; }
        public int LastBar { get; }
        /// <summary>Seconds at the written tempo.</summary>
        public double Length { get; }
        public IReadOnlyList<Click> Clicks { get; }
        public IReadOnlyList<Step> Steps { get; }

        /// <summary>When a bar starts, from the start of the section.</summary>
        public double StartOf(int bar) => Song.Bars[bar].Seconds - _start;

        /// <summary>The played bar and the written position at a time from the start of the section.</summary>
        public (int bar, int tick) Locate(double at)
        {
            double seconds = _start + Math.Max(0, Math.Min(Length, at));
            int bar = Math.Max(FirstBar, Math.Min(LastBar, Song.BarAt(seconds)));
            return (bar, Song.TickAt(bar, seconds));
        }

        static int BeatTicks(Measure measure) => Songs.Song.TicksPerQuarter * 4 / measure.BeatUnit;

        /// <summary>Ticks missing at the start of a pickup bar, whose notes belong to the end of a full bar.</summary>
        static int Missing(Measure measure) =>
            measure.IsPickup ? Math.Max(0, measure.Beats * BeatTicks(measure) - measure.Length) : 0;

        static Accent AccentOf(Measure measure, int beat)
        {
            beat %= measure.Beats;
            if (beat == 0) return Accent.Bar;
            // 6/8, 9/8 and 12/8 are felt in groups of three.
            return measure.BeatUnit >= 8 && measure.Beats > 3 && measure.Beats % 3 == 0 && beat % 3 == 0 ? Accent.Group : Accent.Beat;
        }

        IEnumerable<Click> BarClicks(int bar)
        {
            Measure measure = Song.Song.Measures[Song.Bars[bar].Measure];
            int step = BeatTicks(measure), tick = measure.Start - Missing(measure);
            for (int beat = 0; tick < measure.End; beat++, tick += step)
                if (tick >= measure.Start) yield return new Click(Song.SecondsAt(bar, tick) - _start, AccentOf(measure, beat));
        }

        /// <summary>
        /// The clicks before the music starts at a bar: one bar of them, or two if bars are very short. A
        /// pickup bar gets the beats before it as well, so the player hears where it falls.
        /// </summary>
        public IReadOnlyList<Click> CountIn(int bar)
        {
            Measure measure = Song.Song.Measures[Song.Bars[bar].Measure];
            double secondsPerTick = Song.Song.Tempos.Last(t => t.Tick <= measure.Start || t.Tick == 0).SecondsPerTick;
            double beat = BeatTicks(measure) * secondsPerTick;
            int beats = measure.Beats;
            while (beats < 3) beats += measure.Beats;
            double length = beats * beat + Missing(measure) * secondsPerTick;

            var clicks = new List<Click>();
            for (int i = 0; length - i * beat > 1e-6; i++) clicks.Add(new Click(StartOf(bar) - length + i * beat, AccentOf(measure, i)));
            return clicks;
        }

        IEnumerable<Step> MakeSteps(List<PlayedNote> played)
        {
            var together = new List<PlayedNote>();
            // Grace notes are ornaments of the note they lean on, and too quick to check.
            foreach (PlayedNote note in played.Where(n => n.Bar >= FirstBar && n.Bar <= LastBar && !n.Note.IsGrace).OrderBy(n => n.Seconds))
            {
                if (together.Count > 0 && note.Seconds - together[0].Seconds > TogetherWithin)
                {
                    yield return MakeStep(together);
                    together.Clear();
                }
                together.Add(note);
            }
            if (together.Count > 0) yield return MakeStep(together);
        }

        Step MakeStep(List<PlayedNote> together)
        {
            // Two voices can share one note, which is then struck once.
            int pitches = together.Where(n => (n.Note.Techniques & Technique.Dead) == 0).Select(n => n.Note.Pitch).Distinct().Count();
            return new Step
            {
                At = together[0].Seconds - _start,
                Notes = together.Select(n => n.Note).ToArray(),
                Kind = pitches == 0 ? StepKind.Unjudged : pitches == 1 ? StepKind.Single : StepKind.Chord
            };
        }
    }
}
