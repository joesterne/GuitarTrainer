using System;
using System.Collections.Generic;
using System.Linq;
using GuitarAR.Songs;
using UnityEngine;

namespace GuitarAR.Modes.SheetMusic
{
    public enum SheetView { NotesAndTab, Notes, Tab }

    /// <summary>
    /// Lays a score out in lines and pages. It runs on any thread. Everything is measured in staff spaces.
    /// </summary>
    sealed class SheetLayout
    {
        /// <summary>
        /// The size of a page. Seen 45 degrees wide, a staff space is then about half a degree, so the page
        /// fits Meta's design area for VR Glasses and is still readable there.
        /// </summary>
        public const float PageWidth = 100, PageHeight = 56.5f;

        const float Margin = 2.2f, TabGap = 1.5f, TextSize = 2.3f, ChordSize = 2.7f, FretSize = 2.15f, SystemGap = 1.6f;

        /// <summary>A line of music.</summary>
        public sealed class Line
        {
            public int FirstMeasure, Measures, Page;
            /// <summary>On the page, from its top left corner. Y is negative.</summary>
            public float Top, Bottom;
            /// <summary>Where each moment sits across the page.</summary>
            public readonly List<(int tick, float x)> Moments = new List<(int, float)>();
            public Ink Ink = new Ink();
            public float Height => Ink.Top - Ink.Bottom;
            internal readonly List<Ink> Staves = new List<Ink>();
            internal Ink Tab;
        }

        sealed class Column
        {
            public int Tick, Order;
            public float Left = 0.7f, Right = 0.7f, X;
            public readonly List<Beat> Beats = new List<Beat>();
            public string Chord;
            public readonly List<Lyric> Lyrics = new List<Lyric>();
        }

        sealed class Bar
        {
            public ScoreMeasure Measure;
            public List<Column> Columns;
            /// <summary>Clef, key and time before the notes, and the same if the bar starts a line.</summary>
            public float Lead, LeadAtStart, Content;
            public bool NewClef, NewKey, NewTime;
            public float X, NotesX, End;
        }

        public readonly List<Ink> Pages = new List<Ink>();
        public readonly List<Line> Lines = new List<Line>();
        /// <summary>Pages grow in proportion if a single line of music needs more height.</summary>
        public float Width { get; private set; } = PageWidth;
        public float Height { get; private set; } = PageHeight;

        readonly Score _score;
        readonly Part _part;
        readonly Func<string, float> _measureText;
        readonly bool _notes, _tab;
        readonly Dictionary<Beat, float> _x = new Dictionary<Beat, float>(), _shift = new Dictionary<Beat, float>();
        readonly Dictionary<(int staff, int pitch), (Line line, float x, float y, bool up)> _lastHead = new Dictionary<(int, int), (Line, float, float, bool)>();
        readonly Dictionary<int, (Line line, float x, Note note)> _lastOnString = new Dictionary<int, (Line, float, Note)>();
        List<Bar> _bars;

        /// <param name="measureText">Width of a text of size 1.</param>
        public SheetLayout(Song song, Part part, SheetView view, Func<string, float> measureText = null)
        {
            _part = part;
            _measureText = measureText ?? (s => s.Length * 0.55f);
            bool canTab = part.IsFretted && part.Notes.Any(n => n.String > 0);
            _tab = canTab && view != SheetView.Notes;
            _notes = !canTab || view != SheetView.Tab;
            _score = new Score(song, part);

            for (int attempt = 0; attempt < 4; attempt++)
            {
                Clear();
                _bars = _score.Measures.Select(MakeBar).ToList();
                BreakLines();
                foreach (Line line in Lines) DrawRows(line);
                foreach (Line line in Lines) Assemble(line);
                float room = Height - Margin * 2;
                float tallest = Lines.Count == 0 ? 0 : Lines.Max(l => l.Height);
                if (tallest <= room + 0.01f) break;
                float grow = (tallest + Margin * 2 + 0.5f) / Height;
                Width *= grow;
                Height *= grow;
            }
            MakePages();
        }

        void Clear()
        {
            Lines.Clear();
            _x.Clear();
            _shift.Clear();
            _lastHead.Clear();
            _lastOnString.Clear();
        }

        float WidthOf(string text, float size) => _measureText(text) * size;

        // ---- Across ----

        static float Space(int ticks) => 2.8f * Mathf.Pow(1.36f, Mathf.Max(-1f, Mathf.Log(Mathf.Max(1, ticks) / (Song.TicksPerQuarter / 4f), 2)));

        Bar MakeBar(ScoreMeasure measure)
        {
            Measure source = measure.Source, before = measure.Index > 0 ? _score.Measures[measure.Index - 1].Source : null;
            var bar = new Bar
            {
                Measure = measure,
                NewTime = before == null || before.Beats != source.Beats || before.BeatUnit != source.BeatUnit,
                NewKey = before != null && before.Fifths != source.Fifths && !_part.IsPercussion,
                NewClef = before != null && !measure.Clefs.Select(Key).SequenceEqual(_score.Measures[measure.Index - 1].Clefs.Select(Key))
            };
            float key = _part.IsPercussion ? 0 : Mathf.Abs(source.Fifths) * 0.95f + (source.Fifths == 0 ? 0 : 0.7f);
            float naturals = bar.NewKey ? Naturals(before.Fifths, source.Fifths) * 0.95f + 0.5f : 0;
            float time = bar.NewTime ? 2.6f : 0;
            if (!_notes) key = naturals = 0;
            bar.Lead = 0.7f + (source.RepeatStart ? 1.7f : 0) + (bar.NewClef && _notes ? 3.2f : 0) + (bar.NewKey ? key + naturals : 0) + time;
            bar.LeadAtStart = 0.8f + (source.RepeatStart ? 1.7f : 0) + 3.2f + key + time;

            // Columns: every moment at which something happens.
            var columns = new SortedDictionary<(int, int), Column>();
            Column At(int tick, int order)
            {
                if (!columns.TryGetValue((tick, order), out Column c)) columns[(tick, order)] = c = new Column { Tick = tick, Order = order };
                return c;
            }
            foreach (Beat beat in measure.Beats.Where(b => !b.FillsMeasure)) At(beat.Start, beat.IsGrace ? 0 : 1).Beats.Add(beat);
            if (columns.Count == 0) At(source.Start, 1);

            int near = _score.Song.Format == SongFormat.Midi ? Song.TicksPerQuarter / 4 : 8;
            Column Closest(int tick)
            {
                Column best = columns.Values.Where(c => c.Order == 1).OrderBy(c => Math.Abs(c.Tick - tick)).FirstOrDefault();
                return best != null && Math.Abs(best.Tick - tick) <= near ? best : At(tick, 1);
            }
            foreach (ChordMark chord in _part.Chords.Where(c => c.Tick >= source.Start && c.Tick < source.End)) Closest(chord.Tick).Chord = ChordName(chord.Name);
            foreach (Lyric lyric in _part.Lyrics.Where(l => l.Tick >= source.Start && l.Tick < source.End)) Closest(lyric.Tick).Lyrics.Add(lyric);

            bar.Columns = columns.Values.ToList();
            foreach (Column column in bar.Columns) Measure(column);

            float x = bar.Columns[0].Left, chordEnd = float.MinValue;
            var lyricEnd = new Dictionary<int, float>();
            for (int i = 0; i < bar.Columns.Count; i++)
            {
                Column column = bar.Columns[i];
                if (i > 0)
                {
                    Column last = bar.Columns[i - 1];
                    float gap = last.Order == 0 ? 0 : Space(column.Tick - last.Tick);
                    x += Mathf.Max(gap, last.Right + column.Left + 0.25f);
                }
                if (column.Chord != null)
                {
                    x = Mathf.Max(x, chordEnd + 1.2f);
                    chordEnd = x - 0.6f + WidthOf(column.Chord, ChordSize) * 1.06f;
                }
                foreach (Lyric lyric in column.Lyrics)
                {
                    float half = WidthOf(lyric.Text, TextSize) / 2;
                    if (lyricEnd.TryGetValue(lyric.Verse, out float end)) x = Mathf.Max(x, end + half + 0.7f);
                    else x = Mathf.Max(x, half);
                }
                foreach (Lyric lyric in column.Lyrics) lyricEnd[lyric.Verse] = x + WidthOf(lyric.Text, TextSize) / 2 + (lyric.Hyphen ? 0.6f : 0);
                column.X = x;
            }
            Column final = bar.Columns[bar.Columns.Count - 1];
            bar.Content = Mathf.Max(x + Mathf.Max(Space(source.End - final.Tick), final.Right + 0.5f), chordEnd + 0.6f);
            foreach (float end in lyricEnd.Values) bar.Content = Mathf.Max(bar.Content, end + 0.3f);
            bar.Content = Mathf.Max(bar.Content, 7);
            return bar;
        }

        static (char, int) Key(ClefChange clef) => (clef.Sign, clef.Line);

        static int Naturals(int from, int to) => from * to < 0 || to == 0 ? Math.Abs(from) : Math.Max(0, Math.Abs(from) - Math.Abs(to));

        /// <summary>Files write flats in chord names in several ways.</summary>
        static string ChordName(string name) => name.Replace('\u266F', '#').Replace('\u266D', 'b').Trim();

        void Measure(Column column)
        {
            foreach (Beat beat in column.Beats)
            {
                float scale = beat.IsGrace ? 0.65f : 1f;
                if (_notes)
                {
                    float shift = 0;
                    if (!beat.IsRest && beat.SharesStaff && !beat.StemUp && !beat.IsGrace)
                        foreach (Beat other in column.Beats.Where(o => o != beat && o.Staff == beat.Staff && !o.IsRest && o.StemUp))
                            if (Collide(other, beat)) shift = 1.3f;
                    _shift[beat] = shift;
                    int columns = beat.Heads.Count == 0 ? 0 : AccidentalColumns(beat).Values.DefaultIfEmpty(-1).Max() + 1;
                    bool leftHead = !beat.StemUp && beat.Heads.Any(h => h.Displaced), rightHead = beat.StemUp && beat.Heads.Any(h => h.Displaced);
                    column.Left = Mathf.Max(column.Left, (0.62f + columns * 1.15f + (columns > 0 ? 0.2f : 0) + (leftHead ? 1.15f : 0)) * scale);
                    float flag = beat.Beam == null && beat.Flags > 0 && beat.StemUp && !beat.IsRest ? 0.95f : 0;
                    column.Right = Mathf.Max(column.Right, (0.62f + shift + Mathf.Max(flag, (rightHead ? 1.15f : 0) + beat.Value.Dots * 0.65f)) * scale + 0.1f);
                }
                if (!_tab) continue;
                foreach (Head head in beat.Heads)
                {
                    float half = WidthOf(FretText(head.Note, true), FretSize) * scale / 2 + 0.2f;
                    column.Left = Mathf.Max(column.Left, half + (Strum(beat) != 0 ? 0.9f : 0));
                    column.Right = Mathf.Max(column.Right, half + (head.Note.Bend != null ? 2.4f : 0));
                }
            }
        }

        static bool Collide(Beat upper, Beat lower)
        {
            int bottom = upper.Heads[0].Position, top = lower.Heads[lower.Heads.Count - 1].Position;
            if (bottom > top + 1) return false;
            // Two voices on the same note can share one head if it looks the same.
            return !(bottom == top && Math.Min(4, upper.Value.Denominator) == Math.Min(4, lower.Value.Denominator) &&
                     upper.Value.Dots == lower.Value.Dots && upper.Heads.Count == 1 && lower.Heads.Count == 1);
        }

        /// <summary>Accidentals of a chord go side by side where they would overlap.</summary>
        static Dictionary<Head, int> AccidentalColumns(Beat beat)
        {
            var result = new Dictionary<Head, int>();
            var lowest = new List<int>();
            for (int i = beat.Heads.Count - 1; i >= 0; i--)
            {
                Head head = beat.Heads[i];
                if (head.Accidental == null) continue;
                int column = 0;
                while (column < lowest.Count && lowest[column] - head.Position < 6) column++;
                if (column == lowest.Count) lowest.Add(0);
                lowest[column] = head.Position;
                result[head] = column;
            }
            return result;
        }

        void BreakLines()
        {
            float room = Width - Margin * 2;
            for (int first = 0; first < _bars.Count;)
            {
                float used = _bars[first].LeadAtStart + _bars[first].Content;
                int count = 1;
                while (first + count < _bars.Count && used + _bars[first + count].Lead + _bars[first + count].Content <= room)
                {
                    used += _bars[first + count].Lead + _bars[first + count].Content;
                    count++;
                }
                var line = new Line { FirstMeasure = first, Measures = count };
                Lines.Add(line);

                float leads = _bars.Skip(first).Take(count).Select((b, i) => i == 0 ? b.LeadAtStart : b.Lead).Sum();
                float stretch = (room - leads) / (used - leads);
                // The last line keeps its natural spacing instead of being pulled across the page.
                if (first + count == _bars.Count) stretch = Mathf.Min(stretch, 1.25f);
                float x = 0;
                for (int i = 0; i < count; i++)
                {
                    Bar bar = _bars[first + i];
                    bar.X = x;
                    bar.NotesX = x + (i == 0 ? bar.LeadAtStart : bar.Lead);
                    bar.End = bar.NotesX + bar.Content * stretch;
                    foreach (Column column in bar.Columns)
                    {
                        float at = bar.NotesX + column.X * stretch;
                        if (column.Order == 1) line.Moments.Add((column.Tick, at + Margin));
                        foreach (Beat beat in column.Beats) _x[beat] = at;
                    }
                    foreach (Beat beat in bar.Measure.Beats.Where(b => b.FillsMeasure)) _x[beat] = (bar.NotesX + bar.End) / 2;
                    x = bar.End;
                }
                first += count;
            }
        }

        // ---- Drawing a line of music ----

        void DrawRows(Line line)
        {
            List<Bar> bars = _bars.GetRange(line.FirstMeasure, line.Measures);
            float end = bars[bars.Count - 1].End;
            if (_notes)
                for (int staff = 1; staff <= _part.Staves; staff++)
                {
                    // Added first, because a tie from this line may still be drawn on it later.
                    var ink = new Ink();
                    line.Staves.Add(ink);
                    DrawStaff(ink, line, bars, staff, end);
                }
            if (_tab) line.Tab = DrawTab(line, bars, end);
        }

        /// <summary>Stacks chord names, staves, lyrics and tab, as tightly as what is on them allows.</summary>
        void Assemble(Line line)
        {
            List<Bar> bars = _bars.GetRange(line.FirstMeasure, line.Measures);
            float end = bars[bars.Count - 1].End;
            var above = new Ink();
            float y = 0; // The next thing goes below this.
            var connect = new List<(float top, float bottom)>();

            List<Ink> rows = line.Staves.ToList();
            if (_tab) rows.Add(line.Tab);
            DrawWords(above, bars, end);
            if (!above.IsEmpty)
            {
                line.Ink.Add(above, new Vector2(0, y - above.Top));
                y -= above.Top - above.Bottom + 0.5f;
            }
            for (int i = 0; i < rows.Count; i++)
            {
                Ink row = rows[i];
                float offset = y - row.Top;
                line.Ink.Add(row, new Vector2(0, offset));
                float height = row == line.Tab ? TabGap * (_part.Tuning.Count - 1) : 4;
                connect.Add((offset + height, offset));
                y = offset + row.Bottom - 0.9f;
                if (i > 0 || _part.Lyrics.Count == 0) continue;
                var lyrics = new Ink();
                DrawLyrics(lyrics, bars);
                if (lyrics.IsEmpty) continue;
                line.Ink.Add(lyrics, new Vector2(0, y - lyrics.Top));
                y -= lyrics.Top - lyrics.Bottom + 0.9f;
            }
            if (connect.Count > 1) line.Ink.Line(0, connect[0].top, 0, connect[connect.Count - 1].bottom, 0.18f);
        }

        void DrawStaff(Ink ink, Line line, List<Bar> bars, int staff, float end)
        {
            for (int i = 0; i < 5; i++) ink.Line(0, i, end, i, Signs.LineWidth, Tone.Faint);
            foreach (Bar bar in bars)
            {
                Measure source = bar.Measure.Source;
                bool starts = bar == bars[0];
                ClefChange clef = bar.Measure.Clefs[staff - 1];
                float x = bar.X + (starts ? 0.8f : 0.7f);
                if (starts || bar.NewClef)
                {
                    Signs.Clef(ink, clef.Sign, x, clef.Sign == 'P' ? 2 : clef.Line - 1);
                    x += 3.2f;
                }
                if (!_part.IsPercussion && (starts || bar.NewKey))
                {
                    if (bar.NewKey && !starts)
                    {
                        int from = _bars[bar.Measure.Index - 1].Measure.Source.Fifths, count = Naturals(from, source.Fifths);
                        for (int i = Math.Abs(from) - count; i < Math.Abs(from); i++, x += 0.95f) Signs.Accidental(ink, 0, x + 0.4f, KeyPosition(from, i, clef) / 2f, 0.9f);
                        if (count > 0) x += 0.5f;
                    }
                    for (int i = 0; i < Math.Abs(source.Fifths); i++, x += 0.95f)
                        Signs.Accidental(ink, Math.Sign(source.Fifths), x + 0.4f, KeyPosition(source.Fifths, i, clef) / 2f);
                    if (source.Fifths != 0) x += 0.7f;
                }
                if (bar.NewTime) DrawTime(ink, source, x + 0.95f, 2);
                DrawBarline(ink, bar, 0, 4, new[] { 1.5f, 2.5f });
                if (starts && bar.Measure.Index > 0 && staff == 1) ink.Write((bar.Measure.Index + (_bars[0].Measure.Source.IsPickup ? 0 : 1)).ToString(), 0, clef.Sign == 'G' ? 5.7f : 4.7f, 1.7f, 0, false, Tone.Faint);
            }

            foreach (Bar bar in bars)
            {
                List<Beat> beats = bar.Measure.Beats.Where(b => b.Staff == staff).ToList();
                var stems = new Dictionary<Beat, float>();
                foreach (Beat beat in beats) stems[beat] = StemEnd(beat);
                foreach (var beam in beats.Where(b => b.Beam != null).Select(b => b.Beam).Distinct()) DrawBeam(ink, beam, stems);
                foreach (Beat beat in beats)
                {
                    if (beat.IsRest) DrawRest(ink, beat);
                    else DrawNotes(ink, line, beat, stems[beat]);
                }
                foreach (Tuplet tuplet in bar.Measure.Tuplets.Where(t => t.Beats[0].Staff == staff)) DrawTuplet(ink, tuplet, stems);
            }
        }

        static int KeyPosition(int fifths, int i, ClefChange clef)
        {
            int treble = fifths > 0 ? new[] { 8, 5, 9, 6, 3, 7, 4 }[i] : new[] { 4, 7, 3, 6, 2, 5, 1 }[i];
            // The same letters sit a little lower with the other clefs.
            return clef.Sign == 'F' ? treble - 2 : clef.Sign == 'C' ? treble - 1 + 2 * (clef.Line - 3) : treble;
        }

        void DrawTime(Ink ink, Measure measure, float x, float middle)
        {
            const float size = 2.85f;
            ink.Write(measure.Beats.ToString(), x, middle, size, 0.5f, true);
            ink.Write(measure.BeatUnit.ToString(), x, middle - 2.05f, size, 0.5f, true);
        }

        void DrawBarline(Ink ink, Bar bar, float bottom, float top, float[] dots)
        {
            Measure source = bar.Measure.Source;
            bool last = bar.Measure.Index == _bars.Count - 1;
            float x = bar.End;
            if (source.RepeatStart)
            {
                // After the clef, key and time if there are any here, otherwise on the barline.
                float at = bar.X > 0 && !bar.NewClef && !bar.NewKey && !bar.NewTime ? bar.X : bar.NotesX - 1.7f;
                ink.Box(at, bottom, at + 0.45f, top);
                ink.Line(at + 0.8f, bottom, at + 0.8f, top, 0.15f);
                foreach (float dot in dots) ink.Ellipse(new Vector2(at + 1.25f, dot), 0.2f, 0.2f);
            }
            if (source.RepeatPlays > 0 || last)
            {
                ink.Box(x - 0.45f, bottom, x, top);
                ink.Line(x - 0.8f, bottom, x - 0.8f, top, 0.15f);
                if (source.RepeatPlays > 0)
                    foreach (float dot in dots) ink.Ellipse(new Vector2(x - 1.25f, dot), 0.2f, 0.2f);
            }
            else ink.Line(x, bottom, x, top, 0.16f);
        }

        /// <summary>Height at which the stem ends, away from the heads.</summary>
        static float StemEnd(Beat beat)
        {
            if (beat.IsRest) return 2;
            float low = beat.Heads[0].Position / 2f, high = beat.Heads[beat.Heads.Count - 1].Position / 2f;
            float length = beat.IsGrace ? 2.4f : 3.5f + Mathf.Max(0, beat.Flags - 2) * 0.75f;
            // Notes on ledger lines have stems that reach the middle of the staff.
            float end = beat.StemUp ? high + length : low - length;
            return beat.IsGrace || beat.SharesStaff ? end : beat.StemUp ? Mathf.Max(end, 2) : Mathf.Min(end, 2);
        }

        float StemX(Beat beat) => _x[beat] + _shift[beat] + (beat.StemUp ? 1 : -1) * (Signs.HeadHalf - Signs.StemWidth / 2) * (beat.IsGrace ? 0.65f : 1);

        void DrawBeam(Ink ink, List<Beat> beam, Dictionary<Beat, float> stems)
        {
            bool up = beam[0].StemUp;
            float x0 = StemX(beam[0]), x1 = StemX(beam[beam.Count - 1]), sign = up ? 1 : -1;
            float rise = Mathf.Clamp(stems[beam[beam.Count - 1]] - stems[beam[0]], -1.2f, 1.2f);
            float slope = Mathf.Clamp(rise / (x1 - x0), -0.14f, 0.14f);
            // Raise the beam until every stem is long enough.
            int levels = beam.Max(b => b.Flags);
            float start = up ? float.MinValue : float.MaxValue;
            foreach (Beat beat in beam)
            {
                float tip = beat.StemUp ? beat.Heads[beat.Heads.Count - 1].Position / 2f : beat.Heads[0].Position / 2f;
                float needed = tip + sign * (2.7f + 0.75f * (levels - 1)) - slope * (StemX(beat) - x0);
                start = up ? Mathf.Max(start, needed) : Mathf.Min(start, needed);
            }
            if (!beam[0].SharesStaff) start = up ? Mathf.Max(start, 2.5f) : Mathf.Min(start, 1.5f);
            float At(float x) => start + slope * (x - x0);
            foreach (Beat beat in beam) stems[beat] = At(StemX(beat));

            void Bar(float a, float b, int level)
            {
                float down = -sign * 0.78f * level, thick = -sign * 0.52f;
                ink.Quad(new Vector2(a, At(a) + down), new Vector2(a, At(a) + down + thick), new Vector2(b, At(b) + down + thick), new Vector2(b, At(b) + down));
            }
            float edge = Signs.StemWidth / 2;
            for (int level = 0; level < levels; level++)
            {
                for (int i = 0; i < beam.Count; i++)
                {
                    if (beam[i].Flags <= level) continue;
                    int last = i;
                    while (last + 1 < beam.Count && beam[last + 1].Flags > level) last++;
                    float a = StemX(beam[i]) - edge, b = StemX(beam[last]) + edge;
                    if (last == i)
                    {
                        if (i > 0) a = b - 1.15f;
                        else b = a + 1.15f;
                    }
                    Bar(a, b, level);
                    i = last;
                }
            }
        }

        void DrawRest(Ink ink, Beat beat)
        {
            float x = _x[beat], y = 2;
            if (beat.SharesStaff) y += beat.StemUp ? 2 : -2;
            int denominator = beat.FillsMeasure ? 1 : beat.Value.Denominator;
            Signs.Rest(ink, denominator, x, y);
            for (int i = 0; i < beat.Value.Dots; i++) ink.Ellipse(new Vector2(x + 1.1f + i * 0.6f, y + 0.5f), 0.2f, 0.2f);
        }

        void DrawNotes(Ink ink, Line line, Beat beat, float stemEnd)
        {
            float x = _x[beat] + _shift[beat], scale = beat.IsGrace ? 0.65f : 1;
            Dictionary<Head, int> accidentals = AccidentalColumns(beat);
            float left = beat.Heads.Any(h => h.Displaced) && !beat.StemUp ? 1.15f : 0;
            int low = beat.Heads[0].Position, high = beat.Heads[beat.Heads.Count - 1].Position;
            for (int p = -2; p >= low; p -= 2) ink.Line(x - 1.05f * scale, p / 2f, x + 1.05f * scale, p / 2f, 0.15f);
            for (int p = 10; p <= high; p += 2) ink.Line(x - 1.05f * scale, p / 2f, x + 1.05f * scale, p / 2f, 0.15f);

            float dotX = x + 1.15f * scale + (beat.StemUp && beat.Heads.Any(h => h.Displaced) ? 1.15f : 0);
            var dotted = new HashSet<int>();
            foreach (Head head in beat.Heads)
            {
                float y = head.Position / 2f, at = x + (head.Displaced ? (beat.StemUp ? 1 : -1) * (Signs.HeadHalf * 2 - Signs.StemWidth) * scale : 0);
                Signs.Head(ink, beat.Value, head.IsCross, at, y, scale);
                if (accidentals.TryGetValue(head, out int column))
                    Signs.Accidental(ink, head.Accidental.Value, x - (1.35f + left + column * 1.15f) * scale, y, scale);
                if ((head.Note.Techniques & Technique.Ghost) != 0)
                {
                    ink.Stroke(new Vector2(at - 0.85f, y), Vector2.one, new[] { 0.12f, 0.7f, 0.06f, -0.1f, 0f, 0.14f, 0.12f, -0.7f, 0.06f });
                    ink.Stroke(new Vector2(at + 0.85f, y), Vector2.one, new[] { -0.12f, 0.7f, 0.06f, 0.1f, 0f, 0.14f, -0.12f, -0.7f, 0.06f });
                }
                // Dots of notes on a line move up into the space.
                int dot = head.Position % 2 == 0 ? head.Position + 1 : head.Position;
                if (beat.Value.Dots > 0 && dotted.Add(dot))
                    for (int i = 0; i < beat.Value.Dots; i++) ink.Ellipse(new Vector2(dotX + i * 0.6f, dot / 2f), 0.2f, 0.2f);

                var key = (beat.Staff, head.Note.Pitch);
                if (head.Note.TiedFromPrevious && _lastHead.TryGetValue(key, out var from))
                {
                    float bend = from.up ? -0.75f : 0.75f, gap = from.up ? -0.6f : 0.6f;
                    if (from.line == line) ink.Arc(from.x + 0.5f, from.y + gap, at - 0.5f, y + gap, bend);
                    else
                    {
                        Ink earlier = from.line.Staves[beat.Staff - 1];
                        float edge = _bars[from.line.FirstMeasure + from.line.Measures - 1].End - 0.3f;
                        earlier.Arc(from.x + 0.5f, from.y + gap, Mathf.Max(from.x + 2, edge), from.y + gap, bend);
                        ink.Arc(at - 1.7f, y + gap, at - 0.4f, y + gap, bend * 0.6f);
                    }
                }
                _lastHead[key] = (line, at, y, beat.StemUp);
            }

            Technique all = beat.Heads.Aggregate(Technique.None, (t, h) => t | h.Note.Techniques);
            if (beat.Value.Denominator >= 2)
            {
                float stemX = StemX(beat), root = (beat.StemUp ? low : high) / 2f;
                ink.Line(stemX, root + (beat.StemUp ? 0.15f : -0.15f), stemX, stemEnd, Signs.StemWidth);
                if (beat.Beam == null && beat.Flags > 0) Signs.Flags(ink, beat.Flags, beat.StemUp, stemX, stemEnd, scale);
                if (beat.IsGrace) ink.Line(stemX - 0.6f, stemEnd - (beat.StemUp ? 1.5f : -0.6f), stemX + 0.7f, stemEnd - (beat.StemUp ? 0.6f : -1.5f), 0.1f);
                if ((all & Technique.TremoloPicking) != 0)
                    for (int i = 0; i < 3; i++) ink.Quad(new Vector2(stemX - 0.5f, stemEnd - (beat.StemUp ? 1.4f + i * 0.5f : -1.4f - i * 0.5f)),
                        new Vector2(stemX - 0.5f, stemEnd - (beat.StemUp ? 1.65f + i * 0.5f : -1.15f - i * 0.5f)),
                        new Vector2(stemX + 0.5f, stemEnd - (beat.StemUp ? 1.35f + i * 0.5f : -1.45f - i * 0.5f)),
                        new Vector2(stemX + 0.5f, stemEnd - (beat.StemUp ? 1.1f + i * 0.5f : -1.7f - i * 0.5f)));
            }
            // Staccato and accent go on the side of the heads.
            float side = beat.StemUp ? low / 2f - 1 : high / 2f + 1, away = beat.StemUp ? -1 : 1;
            if ((all & Technique.Staccato) != 0)
            {
                ink.Ellipse(new Vector2(x, side), 0.2f, 0.2f);
                side += away;
            }
            if ((all & Technique.Accent) != 0)
            {
                side = beat.StemUp ? Mathf.Min(side, -1) : Mathf.Max(side, 5);
                ink.Line(x - 0.75f, side + 0.4f, x + 0.75f, side, 0.14f);
                ink.Line(x - 0.75f, side - 0.4f, x + 0.75f, side, 0.14f);
            }
            if ((all & Technique.Trill) != 0) ink.Write("tr", x, Mathf.Max(5, Mathf.Max(high / 2f, stemEnd) + 0.8f), 2, 0.5f, true);
        }

        void DrawTuplet(Ink ink, Tuplet tuplet, Dictionary<Beat, float> stems)
        {
            Beat first = tuplet.Beats[0], last = tuplet.Beats[tuplet.Beats.Count - 1];
            Beat sounding = tuplet.Beats.FirstOrDefault(b => !b.IsRest) ?? first;
            bool up = sounding.StemUp;
            float x0 = _x[first], x1 = _x[last], y = up ? float.MinValue : float.MaxValue;
            foreach (Beat beat in tuplet.Beats)
                y = up ? Mathf.Max(y, beat.IsRest ? 4 : stems[beat]) : Mathf.Min(y, beat.IsRest ? 0 : stems[beat]);
            bool beamed = first.Beam != null && tuplet.Beats.All(b => b.Beam == first.Beam) && first.Beam.Count == tuplet.Beats.Count;
            y += up ? 0.5f : -0.5f;
            y = up ? Mathf.Max(y, 4.6f) : Mathf.Min(y, -0.6f);
            float middle = (x0 + x1) / 2 + (beamed ? (up ? 0.5f : -0.5f) : 0);
            ink.Write(tuplet.Number.ToString(), middle, up ? y : y - 1.25f, 1.8f, 0.5f, true);
            if (beamed) return;
            float line = up ? y + 0.6f : y - 0.6f, hook = up ? -0.7f : 0.7f;
            x0 -= 0.7f;
            x1 += 0.7f;
            ink.Line(x0, line + hook, x0, line, 0.12f);
            ink.Line(x1, line + hook, x1, line, 0.12f);
            if (middle - x0 > 1.2f)
            {
                ink.Line(x0, line, middle - 0.9f, line, 0.12f);
                ink.Line(middle + 0.9f, line, x1, line, 0.12f);
            }
        }

        // ---- Tab ----

        static string FretText(Note note, bool showTied)
        {
            if ((note.Techniques & Technique.Dead) != 0) return "X";
            string fret = note.Fret.ToString();
            if ((note.Techniques & Technique.Harmonic) != 0) fret = "<" + fret + ">";
            return (note.Techniques & Technique.Ghost) != 0 || (note.TiedFromPrevious && showTied) ? "(" + fret + ")" : fret;
        }

        static int Strum(Beat beat)
        {
            Technique all = beat.Heads.Aggregate(Technique.None, (t, h) => t | h.Note.Techniques);
            return beat.Heads.Count < 2 ? 0 : (all & Technique.StrumDown) != 0 ? 1 : (all & Technique.StrumUp) != 0 ? -1 : 0;
        }

        Ink DrawTab(Line line, List<Bar> bars, float end)
        {
            var ink = new Ink();
            int strings = _part.Tuning.Count;
            float height = (strings - 1) * TabGap;
            // String 1, the thinnest, is the top line.
            float Y(int s) => height - (s - 1) * TabGap;
            for (int s = 1; s <= strings; s++) ink.Line(0, Y(s), end, Y(s), Signs.LineWidth, Tone.Faint);
            for (int i = 0; i < 3; i++) ink.Write("TAB".Substring(i, 1), 1.7f, height / 2 + (0.62f - i) * height / 3.6f - 0.25f, Mathf.Min(2.6f, height / 2.9f), 0.5f, true);
            foreach (Bar bar in bars)
            {
                DrawBarline(ink, bar, 0, height, new[] { height * 0.3f, height * 0.7f });
                if (!_notes && bar.NewTime) DrawTime(ink, bar.Measure.Source, bar.NotesX - 1.3f - (bar.Measure.Source.RepeatStart ? 1.7f : 0), height / 2);
                if (!_notes && bar == bars[0] && bar.Measure.Index > 0)
                    ink.Write((bar.Measure.Index + (_bars[0].Measure.Source.IsPickup ? 0 : 1)).ToString(), 0, height + 0.6f, 1.7f, 0, false, Tone.Faint);
            }

            float above = height + 0.9f;
            bool muting = false, ringing = false, lineStarts = true;
            foreach (Beat beat in bars.SelectMany(b => b.Measure.Beats).Where(b => !b.IsRest))
            {
                float x = _x[beat], scale = beat.IsGrace ? 0.7f : 1, size = FretSize * scale;
                Technique all = beat.Heads.Aggregate(Technique.None, (t, h) => t | h.Note.Techniques);
                foreach (Head head in beat.Heads)
                {
                    Note note = head.Note;
                    if (note.String < 1 || note.String > strings) continue;
                    float y = Y(note.String);
                    string text = FretText(note, lineStarts);
                    bool shown = !note.TiedFromPrevious || lineStarts;
                    if (shown)
                    {
                        float half = WidthOf(text, size) / 2 + 0.12f;
                        ink.Box(x - half, y - 0.7f * scale, x + half, y + 0.7f * scale, Tone.Paper);
                        ink.Write(text, x, y - size * 0.355f, size, 0.5f, true);
                    }

                    if (_lastOnString.TryGetValue(note.String, out var from) && from.line == line)
                    {
                        float a = from.x + 0.75f, b = x - 0.75f;
                        if ((from.note.Techniques & Technique.HammerOrPullToNext) != 0 && b > a - 0.5f)
                        {
                            ink.Arc(from.x + 0.2f, y + 0.85f, x - 0.2f, y + 0.85f, 0.6f);
                            ink.Write(note.Fret >= from.note.Fret ? "H" : "P", (from.x + x) / 2, Mathf.Max(above, y + 1.7f), 1.5f, 0.5f);
                        }
                        if ((from.note.Techniques & Technique.SlideToNext) != 0 && b > a)
                        {
                            float tilt = note.Fret >= from.note.Fret ? 0.4f : -0.4f;
                            ink.Line(a, y - tilt, b, y + tilt, 0.15f);
                        }
                    }
                    _lastOnString[note.String] = (line, x, note);
                    if ((note.Techniques & Technique.SlideIn) != 0) ink.Line(x - 1.7f, y - 0.55f, x - 0.75f, y + 0.1f, 0.15f);
                    if ((note.Techniques & Technique.SlideOut) != 0) ink.Line(x + 0.75f, y + 0.1f, x + 1.7f, y - 0.55f, 0.15f);
                    if (note.Bend != null && shown) DrawBend(ink, note, x, y, height);
                }

                int strum = Strum(beat);
                if (strum != 0)
                {
                    List<int> played = beat.Heads.Select(h => h.Note.String).Where(s => s >= 1 && s <= strings).ToList();
                    if (played.Count > 1)
                    {
                        // Down strokes run from the thick to the thin strings, which is up the page.
                        float from = Y(strum > 0 ? played.Max() : played.Min()), to = Y(strum > 0 ? played.Min() : played.Max());
                        float at = x - WidthOf("0", FretSize) / 2 - 0.75f, tip = strum > 0 ? -0.6f : 0.6f;
                        ink.Line(at, from, at, to, 0.15f);
                        ink.Line(at - 0.35f, to + tip, at, to, 0.15f);
                        ink.Line(at + 0.35f, to + tip, at, to, 0.15f);
                    }
                }
                if ((all & Technique.Vibrato) != 0)
                    for (int i = 0; i < 4; i++) ink.Stroke(new Vector2(x + i * 0.8f, above + 0.3f), Vector2.one, new[] { 0, 0, 0.12f, 0.2f, 0.28f, 0.24f, 0.6f, -0.28f, 0.24f, 0.8f, 0, 0.12f }, 3);
                if ((all & Technique.Tapped) != 0) ink.Write("T", x, above, 1.7f, 0.5f, true);
                bool mutes = (all & Technique.PalmMute) != 0, rings = (all & Technique.LetRing) != 0;
                if (mutes && !muting) ink.Write("P.M.", x - 0.6f, -2.2f, 1.7f);
                else if (rings && !ringing) ink.Write("let ring", x - 0.6f, -2.2f, 1.7f);
                muting = mutes;
                ringing = rings;
                lineStarts = false;
            }
            return ink;
        }

        static void DrawBend(Ink ink, Note note, float x, float y, float height)
        {
            float most = note.Bend.Max(b => b.Semitones);
            if (most <= 0) return;
            float quarters = Mathf.Round(most * 2) / 4f; // In whole steps.
            string whole = quarters >= 1 ? ((int)quarters).ToString() : "", rest = new[] { "", "\u00BC", "\u00BD", "\u00BE" }[Mathf.RoundToInt((quarters - (int)quarters) * 4) % 4];
            string text = quarters == 1 ? "full" : whole + rest;
            float tip = height + 0.9f, at = x + 1.9f;
            ink.Stroke(new Vector2(x + 0.8f, y), Vector2.one, new[] { 0, 0, 0.14f, 0.8f, (tip - y) * 0.25f, 0.14f, 1.1f, tip - y, 0.14f });
            ink.Quad(new Vector2(at - 0.4f, tip), new Vector2(at, tip + 0.75f), new Vector2(at + 0.4f, tip), new Vector2(at, tip));
            ink.Write(text, at, tip + 1, 1.6f, 0.5f);
            if (note.Bend[note.Bend.Count - 1].Semitones < most - 0.4f)
                ink.Stroke(new Vector2(at, tip), Vector2.one, new[] { 0, 0, 0.14f, 0.7f, -0.6f, 0.14f, 1f, y - tip + 0.6f, 0.14f });
        }

        // ---- Words ----

        void DrawWords(Ink ink, List<Bar> bars, float end)
        {
            var chords = new Ink();
            foreach (Bar bar in bars)
                foreach (Column column in bar.Columns.Where(c => c.Chord != null))
                {
                    float x = column.Beats.Count > 0 ? _x[column.Beats[0]] : bar.NotesX + column.X * (bar.End - bar.NotesX) / bar.Content;
                    chords.Write(column.Chord, x - 0.6f, 0, ChordSize, 0, true, Tone.Accent);
                }

            var endings = new Ink();
            for (int i = 0; i < bars.Count; i++)
            {
                int which = bars[i].Measure.Source.Endings;
                if (which == 0) continue;
                int index = bars[i].Measure.Index;
                int last = i;
                while (last + 1 < bars.Count && bars[last + 1].Measure.Source.Endings == which && bars[last].Measure.Source.RepeatPlays == 0) last++;
                float x0 = bars[i].X + 0.2f, x1 = bars[last].End - 0.2f;
                endings.Line(x0, 1.7f, x1, 1.7f, 0.14f);
                if (index == 0 || _bars[index - 1].Measure.Source.Endings != which)
                {
                    endings.Line(x0, 0, x0, 1.7f, 0.14f);
                    endings.Write(string.Join(" ", Enumerable.Range(0, 31).Where(b => (which >> b & 1) != 0).Select(b => b + 1 + ".")), x0 + 0.5f, 0, 1.8f);
                }
                if (bars[last].Measure.Source.RepeatPlays > 0) endings.Line(x1, 0, x1, 1.7f, 0.14f);
                i = last;
            }

            var words = new Ink();
            float cursor = 0;
            foreach (Bar bar in bars)
            {
                Measure source = bar.Measure.Source;
                float x = Mathf.Max(cursor, bar.X + 0.1f);
                void Word(string text, float size, bool bold)
                {
                    words.Write(text, x, 0, size, 0, bold);
                    x += WidthOf(text, size) * (bold ? 1.08f : 1) + 1.4f;
                }
                if ((source.Marks & (MeasureMarks.Segno | MeasureMarks.SegnoSegno)) != 0) { Signs.Segno(words, x + 0.8f, 0.8f); x += 2.6f; }
                if ((source.Marks & (MeasureMarks.Coda | MeasureMarks.DoubleCoda)) != 0) { Signs.Coda(words, x + 1, 0.8f); x += 3; }
                if (!string.IsNullOrEmpty(source.Section)) Word(source.Section, TextSize, true);
                if (TempoToShow(bar.Measure.Index) is double tempo)
                {
                    Signs.Head(words, new NoteValue(4), false, x + 0.6f, 0.3f, 0.8f);
                    words.Line(x + 1.05f, 0.4f, x + 1.05f, 2.4f, 0.12f);
                    x += 1.8f;
                    Word("= " + Math.Round(tempo), 2.1f, false);
                }
                Swing before = bar.Measure.Index > 0 ? _bars[bar.Measure.Index - 1].Measure.Source.Swing : Swing.None;
                if (source.Swing != before) Word(source.Swing == Swing.None ? "Straight" : source.Swing == Swing.Eighths ? "Swing" : "Swing 16ths", 2.1f, false);

                string jump = string.Join("  ", new[]
                {
                    source.RepeatPlays > 2 ? "Play " + source.RepeatPlays + " times" : "",
                    (source.Marks & MeasureMarks.ToCoda) != 0 ? "To Coda" : (source.Marks & MeasureMarks.ToDoubleCoda) != 0 ? "To double Coda" : "",
                    (source.Marks & MeasureMarks.Fine) != 0 ? "Fine" : "",
                    source.Jump == Jump.DaCapo ? "D.C." : source.Jump == Jump.DalSegno ? "D.S." : source.Jump == Jump.DalSegnoSegno ? "D.S.S." : ""
                }.Where(s => s.Length > 0));
                if (jump.Length > 0)
                {
                    float width = WidthOf(jump, 2.1f) * 1.08f;
                    float at = Mathf.Max(x, bar.End - width);
                    words.Write(jump, at, 0, 2.1f, 0, true);
                    x = at + width + 1.4f;
                }
                cursor = Mathf.Max(cursor, x == bar.X + 0.1f ? cursor : x);
            }

            float y = 0;
            foreach (Ink row in new[] { words, endings, chords })
            {
                if (row.IsEmpty) continue;
                ink.Add(row, new Vector2(0, y - row.Top));
                y -= row.Top - row.Bottom + 0.4f;
            }
        }

        double? TempoToShow(int index)
        {
            Song song = _score.Song;
            double TempoAt(int tick) => song.Tempos.Last(t => t.Tick <= Math.Max(0, tick)).QuartersPerMinute;
            if (song.Tempos.Count == 0) return null;
            double now = TempoAt(song.Measures[index].Start);
            if (index == 0) return now;
            // Recorded MIDI files drift all the time. Only real changes are worth printing.
            double before = TempoAt(song.Measures[index - 1].Start), limit = song.Format == SongFormat.Midi ? 0.08 : 0.005;
            return Math.Abs(now / before - 1) > limit ? now : (double?)null;
        }

        void DrawLyrics(Ink ink, List<Bar> bars)
        {
            foreach (var verse in bars.SelectMany(b => b.Columns.SelectMany(c => c.Lyrics.Select(l => (bar: b, column: c, lyric: l)))).GroupBy(l => l.lyric.Verse).OrderBy(g => g.Key).Select((g, i) => (g, i)))
            {
                float y = -verse.i * 2.7f, lastEnd = 0;
                bool hyphen = false;
                foreach (var (bar, column, lyric) in verse.g)
                {
                    float x = column.Beats.Count > 0 ? _x[column.Beats[0]] : bar.NotesX + column.X * (bar.End - bar.NotesX) / bar.Content;
                    float half = WidthOf(lyric.Text, TextSize) / 2;
                    ink.Write(lyric.Text, x, y, TextSize, 0.5f);
                    if (hyphen) ink.Line((lastEnd + x - half) / 2 - 0.3f, y + 0.7f, (lastEnd + x - half) / 2 + 0.3f, y + 0.7f, 0.18f);
                    lastEnd = x + half;
                    hyphen = lyric.Hyphen;
                }
            }
        }

        // ---- Pages ----

        void MakePages()
        {
            Song song = _score.Song;
            float room = Height - Margin * 2;
            for (int first = 0; first < Lines.Count;)
            {
                var page = new Ink();
                float header = 0;
                if (first == 0)
                {
                    string by = song.Composer.Length > 0 ? song.Composer : song.Artist;
                    if (Lines[0].Height + 4.6f <= room)
                    {
                        page.Write(Fit(song.Title, 3.4f, (Width - Margin * 2) * 0.6f), Margin, -Margin - 2.5f, 3.4f, 0, true);
                        page.Write(Fit(by, 2, (Width - Margin * 2) * 0.36f), Width - Margin, -Margin - 2.5f, 2, 1, false, Tone.Faint);
                        header = 4.6f;
                    }
                }
                int count = 0;
                float used = header;
                while (first + count < Lines.Count)
                {
                    float needed = Lines[first + count].Height + (count > 0 ? SystemGap : 0);
                    if (count > 0 && used + needed > room) break;
                    used += needed;
                    count++;
                }
                // Spread the lines over the page, unless it is the last one.
                float spare = count > 1 ? Mathf.Clamp((room - used) / (count - 1), 0, 5) : 0;
                float y = -Margin - header;
                for (int i = 0; i < count; i++)
                {
                    Line line = Lines[first + i];
                    float offset = y - line.Ink.Top;
                    page.Add(line.Ink, new Vector2(Margin, offset));
                    line.Page = Pages.Count;
                    line.Top = y;
                    line.Bottom = y - line.Height;
                    y -= line.Height + SystemGap + spare;
                }
                Pages.Add(page);
                first += count;
            }
        }

        string Fit(string text, float size, float room)
        {
            if (WidthOf(text, size) * 1.08f <= room) return text;
            while (text.Length > 1 && WidthOf(text + "...", size) * 1.08f > room) text = text.Substring(0, text.Length - 1);
            return text.TrimEnd() + "...";
        }
    }
}
