using System;
using System.Collections.Generic;

namespace GuitarAR.Songs
{
    /// <summary>
    /// The song in the order and at the times it is really played: repeats, endings and jumps such as
    /// "D.S. al Coda" are followed, and tempo changes are turned into seconds.
    /// </summary>
    public sealed class PlayedSong
    {
        /// <summary>No sensible song is longer. Stops damaged files from repeating for ever.</summary>
        const int MaxBars = 20000;

        readonly List<PlayedBar> _bars = new List<PlayedBar>();

        public PlayedSong(Song song)
        {
            Song = song;
            double seconds = 0;
            foreach (int index in Order(song.Measures))
            {
                Measure measure = song.Measures[index];
                double length = Seconds(measure.Start, measure.End);
                _bars.Add(new PlayedBar(index, seconds, length));
                seconds += length;
            }
            Duration = seconds;
        }

        public Song Song { get; }
        /// <summary>Length in seconds at the written tempo.</summary>
        public double Duration { get; }
        public IReadOnlyList<PlayedBar> Bars => _bars;

        /// <summary>When a written position is reached in one particular played bar.</summary>
        public double SecondsAt(int bar, int tick) =>
            _bars[bar].Seconds + Seconds(Song.Measures[_bars[bar].Measure].Start, tick);

        /// <summary>The played bar that sounds at a time in seconds. Times outside the song give the first or last bar.</summary>
        public int BarAt(double seconds)
        {
            int low = 0, high = _bars.Count - 1;
            while (low < high)
            {
                int middle = (low + high + 1) / 2;
                if (_bars[middle].Seconds <= seconds) low = middle;
                else high = middle - 1;
            }
            return low;
        }

        /// <summary>The written position that sounds at a time in seconds. The opposite of <see cref="SecondsAt"/>.</summary>
        public int TickAt(int bar, double seconds)
        {
            Measure measure = Song.Measures[_bars[bar].Measure];
            double left = seconds - _bars[bar].Seconds;
            int tick = measure.Start;
            List<TempoChange> tempos = Song.Tempos;
            for (int i = 0; i < tempos.Count && left > 0; i++)
            {
                int end = i + 1 < tempos.Count ? Math.Min(measure.End, tempos[i + 1].Tick) : measure.End;
                if (end <= tick) continue;
                double length = (end - tick) * tempos[i].SecondsPerTick;
                if (left < length) return tick + (int)(left / tempos[i].SecondsPerTick);
                left -= length;
                tick = end;
            }
            return tick;
        }

        /// <summary>Every struck note of a part, in playing order, with repeats written out.</summary>
        public List<PlayedNote> Notes(Part part)
        {
            var byMeasure = new List<Note>[Song.Measures.Count];
            foreach (Note note in part.StruckNotes())
            {
                int index = Song.MeasureIndexAt(note.Start);
                (byMeasure[index] ??= new List<Note>()).Add(note);
            }

            var result = new List<PlayedNote>();
            for (int bar = 0; bar < _bars.Count; bar++)
            {
                List<Note> notes = byMeasure[_bars[bar].Measure];
                if (notes == null) continue;
                foreach (Note note in notes)
                    result.Add(new PlayedNote(note, bar, SecondsAt(bar, note.Start), Seconds(note.Start, note.End)));
            }
            return result;
        }

        /// <summary>Seconds between two written positions, ignoring repeats.</summary>
        double Seconds(int from, int to)
        {
            List<TempoChange> tempos = Song.Tempos;
            double sum = 0;
            for (int i = 0; i < tempos.Count; i++)
            {
                if (i > 0 && tempos[i].Tick >= to) break;
                int start = i == 0 ? from : Math.Max(from, tempos[i].Tick);
                int end = i + 1 < tempos.Count ? Math.Min(to, tempos[i + 1].Tick) : to;
                if (end > start) sum += (end - start) * tempos[i].SecondsPerTick;
            }
            return sum;
        }

        static IEnumerable<int> Order(List<Measure> measures)
        {
            int i = 0, repeatStart = 0, pass = 1, count = 0;
            bool jumped = false;
            var jumpsTaken = new HashSet<int>();

            while (i < measures.Count && count < MaxBars)
            {
                Measure m = measures[i];
                bool newSection = m.RepeatStart || (m.Endings == 0 && i > 0 && EndsRepeatGroup(measures, i - 1));
                if (newSection && i > repeatStart)
                {
                    repeatStart = i;
                    pass = 1;
                }

                if (m.Endings != 0)
                {
                    // After a jump back, repeats are not taken again and the last ending is played.
                    int wanted = jumped ? HighestEnding(measures, repeatStart) : pass;
                    if ((m.Endings & Bit(wanted)) == 0)
                    {
                        i++;
                        continue;
                    }
                }

                yield return i;
                count++;

                if (m.RepeatPlays > 0 && !jumped && pass < Math.Max(m.RepeatPlays, HighestEnding(measures, repeatStart)))
                {
                    pass++;
                    i = repeatStart;
                    continue;
                }

                if (jumped)
                {
                    if ((m.Marks & MeasureMarks.Fine) != 0) yield break;
                    int coda = (m.Marks & MeasureMarks.ToCoda) != 0 ? Find(measures, MeasureMarks.Coda)
                        : (m.Marks & MeasureMarks.ToDoubleCoda) != 0 ? Find(measures, MeasureMarks.DoubleCoda) : -1;
                    if (coda > i)
                    {
                        i = repeatStart = coda;
                        pass = 1;
                        jumped = false; // The coda is new music, so its own repeats count.
                        continue;
                    }
                }

                if (m.Jump != Jump.None && jumpsTaken.Add(i))
                {
                    int target = m.Jump == Jump.DaCapo ? 0
                        : Find(measures, m.Jump == Jump.DalSegno ? MeasureMarks.Segno : MeasureMarks.SegnoSegno);
                    if (target >= 0)
                    {
                        jumped = true;
                        i = target;
                        repeatStart = RepeatStartBefore(measures, target);
                        pass = 1;
                        continue;
                    }
                }
                i++;
            }
        }

        static int Bit(int ending) => ending < 1 || ending > 30 ? 0 : 1 << (ending - 1);

        static bool EndsRepeatGroup(List<Measure> measures, int i) =>
            measures[i].RepeatPlays > 0 || (measures[i].Endings != 0 && measures[i + 1].Endings == 0);

        static int RepeatStartBefore(List<Measure> measures, int i)
        {
            while (i > 0 && !measures[i].RepeatStart && !(measures[i].Endings == 0 && EndsRepeatGroup(measures, i - 1))) i--;
            return i;
        }

        /// <summary>The number of the last ending that belongs to the repeat that starts here.</summary>
        static int HighestEnding(List<Measure> measures, int repeatStart)
        {
            int mask = 0;
            for (int i = repeatStart; i < measures.Count; i++)
            {
                if (i > repeatStart && (measures[i].RepeatStart || (measures[i].Endings == 0 && EndsRepeatGroup(measures, i - 1)))) break;
                mask |= measures[i].Endings;
            }
            int highest = 0;
            while (mask != 0)
            {
                highest++;
                mask >>= 1;
            }
            return highest;
        }

        static int Find(List<Measure> measures, MeasureMarks mark) => measures.FindIndex(m => (m.Marks & mark) != 0);
    }

    public readonly struct PlayedBar
    {
        public PlayedBar(int measure, double seconds, double duration)
        {
            Measure = measure;
            Seconds = seconds;
            Duration = duration;
        }

        /// <summary>Index into <see cref="Song.Measures"/>.</summary>
        public int Measure { get; }
        public double Seconds { get; }
        public double Duration { get; }
    }

    public readonly struct PlayedNote
    {
        public PlayedNote(Note note, int bar, double seconds, double duration)
        {
            Note = note;
            Bar = bar;
            Seconds = seconds;
            Duration = duration;
        }

        public Note Note { get; }
        /// <summary>Index into <see cref="PlayedSong.Bars"/>.</summary>
        public int Bar { get; }
        public double Seconds { get; }
        public double Duration { get; }
    }
}
