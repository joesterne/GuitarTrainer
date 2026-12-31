using System;
using System.Collections.Generic;
using System.Linq;
using GuitarAR.Songs;

namespace GuitarAR.Modes.SheetMusic
{
    /// <summary>
    /// MIDI files only say when each note sounds. This writes them down: it moves notes to the nearest
    /// sensible place in the beat, gives them note values, ties and rests. The result has one voice, so a
    /// note that rings on under others is written up to the next one.
    /// </summary>
    static class MidiNotation
    {
        const int Quarter = Song.TicksPerQuarter, Finest = Quarter / 8, Triplet = Quarter / 3;

        public static void Write(Song song, Part part, List<Note> notes, List<Rest> rests)
        {
            // Snap every start, a beat at a time, because each beat has its own division.
            var grids = new Dictionary<int, int>();
            List<Note> struck = part.StruckNotes().Where(n => !n.IsGrace).ToList();
            foreach (var beat in struck.GroupBy(n => BeatStart(song, n.Start))) grids[beat.Key] = GridOf(song, beat.Key, beat.ToList());
            int GridAt(int beat) => grids.TryGetValue(beat, out int g) ? g : Quarter / 4;
            int Snap(int tick)
            {
                int beat = BeatStart(song, tick), end = song.Measures[song.MeasureIndexAt(tick)].End, grid = GridAt(beat);
                return Math.Min(end, beat + (int)Math.Round((tick - beat) / (double)grid) * grid);
            }

            var chords = new SortedDictionary<int, List<Note>>();
            foreach (Note note in struck)
            {
                int start = Snap(note.Start);
                if (start >= song.Length) continue;
                if (!chords.TryGetValue(start, out List<Note> chord)) chords[start] = chord = new List<Note>();
                if (chord.All(n => n.Pitch != note.Pitch)) chord.Add(note);
            }

            int written = 0;
            int[] starts = chords.Keys.ToArray();
            for (int i = 0; i < starts.Length; i++)
            {
                int start = starts[i], next = i + 1 < starts.Length ? starts[i + 1] : song.Length;
                int shortest = GridAt(BeatStart(song, start)) == Triplet ? Triplet : Finest;
                int end = Math.Min(next, Math.Max(Snap(chords[start].Max(n => n.End)), start + shortest));
                // Players let go a little early. Small gaps are not meant as rests.
                int barEnd = song.Measures[song.MeasureIndexAt(start)].End;
                int until = Math.Min(next, Math.Max(barEnd, end));
                if (until - end <= Quarter / 2 || end - start >= (until - start) * 0.7) end = until;

                foreach (var (at, value) in Pieces(song, written, start))
                    rests.Add(new Rest { Start = at, Duration = (int)Math.Round(value.Ticks), Value = value });
                bool first = true;
                foreach (var (at, value) in Pieces(song, start, end))
                {
                    foreach (Note source in chords[start].OrderBy(n => n.Pitch))
                    {
                        Note note = source.Clone();
                        note.Start = at;
                        note.Duration = (int)Math.Round(value.Ticks);
                        note.Value = value;
                        note.TiedFromPrevious = !first;
                        notes.Add(note);
                    }
                    first = false;
                }
                written = end;
            }
            foreach (var (at, value) in Pieces(song, written, song.Length))
                rests.Add(new Rest { Start = at, Duration = (int)Math.Round(value.Ticks), Value = value });
        }

        /// <summary>Beats are counted from the barline, because in 7/8 every other bar starts halfway a quarter.</summary>
        static int BeatStart(Song song, int tick)
        {
            int start = song.Measures[song.MeasureIndexAt(tick)].Start;
            return start + (tick - start) / Quarter * Quarter;
        }

        /// <summary>Sixteenths, unless triplets fit clearly better or notes would fall on top of each other.</summary>
        static int GridOf(Song song, int beat, List<Note> notes)
        {
            double Error(int grid) => notes.Sum(n =>
            {
                int inBeat = n.Start - beat;
                return Math.Abs(inBeat - Math.Round(inBeat / (double)grid) * grid);
            });
            int Places(int grid) => notes.Select(n => (int)Math.Round((n.Start - beat) / (double)grid)).Distinct().Count();

            const int sixteenth = Quarter / 4;
            Measure measure = song.Measures[song.MeasureIndexAt(notes[0].Start)];
            if (!IsCompound(measure) && beat + Quarter <= measure.End && Error(Triplet) < Error(sixteenth) * 0.6 && Places(Triplet) >= Places(sixteenth)) return Triplet;
            return Places(Finest) > Places(sixteenth) && Error(Finest) < Error(sixteenth) * 0.5 ? Finest : sixteenth;
        }

        /// <summary>Beats of three eighths, as in 6/8.</summary>
        public static bool IsCompound(Measure measure) => measure.BeatUnit >= 8 && measure.Beats % 3 == 0;

        static readonly NoteValue[] Values =
        {
            new NoteValue(1), new NoteValue(2, 1), new NoteValue(2), new NoteValue(4, 1), new NoteValue(4),
            new NoteValue(8, 1), new NoteValue(8), new NoteValue(16, 1), new NoteValue(16), new NoteValue(32)
        };

        /// <summary>Splits a stretch of time into note values that never hide a barline or a beat.</summary>
        internal static IEnumerable<(int at, NoteValue value)> Pieces(Song song, int from, int to)
        {
            while (from < to)
            {
                Measure measure = song.Measures[song.MeasureIndexAt(from)];
                int stop = Math.Min(to, measure.End), beat = IsCompound(measure) ? Quarter * 3 / 2 : Quarter;
                int inMeasure = from - measure.Start, intoBeat = inMeasure % beat;
                int left = stop - from, leftInBeat = Math.Min(left, beat - intoBeat);
                if (left < Finest / 2) { from = stop; continue; }

                NoteValue value;
                if (intoBeat % Finest != 0 || (leftInBeat % Finest != 0 && leftInBeat < beat - intoBeat))
                {
                    // Inside a triplet.
                    value = new NoteValue(leftInBeat >= Quarter * 2 / 3 ? 4 : 8, 0, 3, 2);
                }
                else
                {
                    value = Values[Values.Length - 1];
                    foreach (NoteValue candidate in Values)
                    {
                        int length = (int)candidate.Ticks;
                        bool fits = length <= leftInBeat ||
                                    (intoBeat == 0 && length <= left && length % beat == 0 && StartsWell(inMeasure / beat, length / beat, measure, beat));
                        if (!fits) continue;
                        value = candidate;
                        break;
                    }
                }
                yield return (from, value);
                from += Math.Max(1, (int)Math.Round(value.Ticks));
            }
        }

        /// <summary>In four beats, the middle of the bar should stay visible.</summary>
        static bool StartsWell(int beatIndex, int beats, Measure measure, int beat) =>
            measure.Length != beat * 4 || beatIndex == 0 || (beatIndex == 2 && beats == 2) || beats == 1;
    }
}
