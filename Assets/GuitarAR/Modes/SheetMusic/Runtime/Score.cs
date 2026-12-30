using System;
using System.Collections.Generic;
using System.Linq;
using GuitarAR.Songs;

namespace GuitarAR.Modes.SheetMusic
{
    /// <summary>One notehead: where it sits, and the accidental to print, if any.</summary>
    sealed class Head
    {
        public Note Note;
        /// <summary>Lines and spaces up from the bottom line of the staff. 0 is that line, 8 the top one.</summary>
        public int Position;
        /// <summary>2 double sharp, 1 sharp, 0 natural, -1 flat, -2 double flat. Null prints nothing.</summary>
        public int? Accidental;
        /// <summary>A cross instead of an oval, for cymbals and muted strings.</summary>
        public bool IsCross;
        public bool HasHalo;
        /// <summary>Moved to the other side of the stem, because its neighbour is in the way.</summary>
        public bool Displaced;
    }

    /// <summary>A chord, a note or a rest: everything one voice does at one moment.</summary>
    sealed class Beat
    {
        public int Start, Duration, Voice, Staff;
        public NoteValue Value;
        public bool IsGrace, FillsMeasure;
        /// <summary>From low to high. Empty for a rest.</summary>
        public readonly List<Head> Heads = new List<Head>();
        public bool IsRest => Heads.Count == 0;
        public bool StemUp = true;
        /// <summary>True if other notes share the staff, so stems and rests must keep to their own side.</summary>
        public bool SharesStaff;
        public List<Beat> Beam;
        public int End => Start + Duration;
        public int Flags => Value.Denominator < 8 ? 0 : (int)Math.Round(Math.Log(Value.Denominator, 2)) - 2;
    }

    sealed class Tuplet
    {
        public readonly List<Beat> Beats = new List<Beat>();
        public int Number;
    }

    sealed class ScoreMeasure
    {
        public int Index;
        public Measure Source;
        public readonly List<Beat> Beats = new List<Beat>();
        public readonly List<Tuplet> Tuplets = new List<Tuplet>();
        /// <summary>The clef at the start of the measure, for each staff.</summary>
        public ClefChange[] Clefs;
    }

    /// <summary>A part turned into notation: positions, accidentals, stems, beams and tuplets, but no layout.</summary>
    sealed class Score
    {
        const int Quarter = Song.TicksPerQuarter;

        public readonly Song Song;
        public readonly Part Part;
        public readonly List<ScoreMeasure> Measures = new List<ScoreMeasure>();

        public Score(Song song, Part part)
        {
            Song = song;
            Part = part;
            List<Note> notes = part.Notes;
            List<Rest> rests = part.Rests;
            if (song.Format == SongFormat.Midi)
            {
                notes = new List<Note>();
                rests = new List<Rest>();
                MidiNotation.Write(song, part, notes, rests);
            }

            var measures = song.Measures.Select((m, i) => new ScoreMeasure { Index = i, Source = m }).ToArray();
            Measures.AddRange(measures);
            foreach (ScoreMeasure measure in measures)
                measure.Clefs = Enumerable.Range(1, part.Staves).Select(s => ClefAt(measure.Source.Start, s)).ToArray();

            foreach (var group in notes.GroupBy(n => (measure: song.MeasureIndexAt(n.Start), n.Start, n.Voice, n.Staff, n.IsGrace)))
            {
                Note first = group.First();
                var beat = new Beat
                {
                    Start = first.Start, Duration = first.Duration, Voice = first.Voice, Staff = StaffOf(first.Staff),
                    IsGrace = first.IsGrace, Value = first.Value ?? Nearest(first.Duration)
                };
                ClefChange clef = ClefAt(beat.Start, beat.Staff);
                foreach (Note note in group) beat.Heads.Add(MakeHead(note, measures[group.Key.measure].Source, clef));
                beat.Heads.Sort((a, b) => a.Position != b.Position ? a.Position.CompareTo(b.Position) : a.Note.Pitch.CompareTo(b.Note.Pitch));
                measures[group.Key.measure].Beats.Add(beat);
            }
            foreach (Rest rest in rests)
            {
                int index = song.MeasureIndexAt(rest.Start);
                Measure measure = song.Measures[index];
                bool fills = rest.Start == measure.Start && Math.Abs(rest.Duration - measure.Length) <= 4;
                measures[index].Beats.Add(new Beat
                {
                    Start = rest.Start, Duration = rest.Duration, Voice = rest.Voice, Staff = StaffOf(rest.Staff), FillsMeasure = fills,
                    Value = fills ? new NoteValue(1) : rest.Value ?? Nearest(rest.Duration)
                });
            }

            foreach (ScoreMeasure measure in measures)
                for (int staff = 1; staff <= part.Staves; staff++) Finish(measure, staff);
        }

        int StaffOf(int staff) => Math.Max(1, Math.Min(Part.Staves, staff));

        void Finish(ScoreMeasure measure, int staff)
        {
            Measure source = measure.Source;
            if (measure.Beats.All(b => b.Staff != staff))
                measure.Beats.Add(new Beat { Start = source.Start, Duration = source.Length, Voice = 1, Staff = staff, FillsMeasure = true, Value = new NoteValue(1) });

            List<Beat> beats = measure.Beats.Where(b => b.Staff == staff).ToList();
            // A voice that only rests adds nothing when another one plays.
            if (beats.Any(b => !b.IsRest))
            {
                var silent = beats.GroupBy(b => b.Voice).Where(v => v.All(b => b.IsRest)).SelectMany(v => v).ToList();
                foreach (Beat beat in silent)
                {
                    beats.Remove(beat);
                    measure.Beats.Remove(beat);
                }
            }
            measure.Beats.Sort((a, b) => a.Start != b.Start ? a.Start.CompareTo(b.Start) : b.IsGrace.CompareTo(a.IsGrace));
            beats.Sort((a, b) => a.Start != b.Start ? a.Start.CompareTo(b.Start) : b.IsGrace.CompareTo(a.IsGrace));

            int[] voices = beats.Select(b => b.Voice).Distinct().OrderBy(v => v).ToArray();
            foreach (Beat beat in beats)
            {
                beat.SharesStaff = voices.Length > 1;
                beat.StemUp = voices.Length > 1 ? Array.IndexOf(voices, beat.Voice) % 2 == 0
                    : beat.IsGrace || beat.IsRest || beat.Heads[0].Position + beat.Heads[beat.Heads.Count - 1].Position < 8;
            }
            foreach (int voice in voices)
            {
                List<Beat> line = beats.Where(b => b.Voice == voice && !b.IsGrace).ToList();
                MakeBeams(source, line);
                MakeTuplets(measure, line);
            }
            foreach (Beat beat in beats) Displace(beat);
            AddAccidentals(source, beats);
        }

        static void Displace(Beat beat)
        {
            int count = beat.Heads.Count;
            for (int i = 1; i < count; i++)
            {
                // Work away from the end of the chord where the stem starts.
                Head head = beat.Heads[beat.StemUp ? i : count - 1 - i], before = beat.Heads[beat.StemUp ? i - 1 : count - i];
                head.Displaced = Math.Abs(head.Position - before.Position) <= 1 && !before.Displaced;
            }
        }

        // ---- Pitch ----

        Head MakeHead(Note note, Measure measure, ClefChange clef)
        {
            var head = new Head { Note = note, IsCross = (note.Techniques & Technique.Dead) != 0 };
            if (Part.IsPercussion)
            {
                int drum = note.Spelling is Spelling shown ? DiatonicOf(shown) : DrumPosition(note.Pitch);
                head.Position = drum - 30;
                head.IsCross |= IsCymbal(note.Pitch);
                return head;
            }
            Spelling spelling = SpellingOf(note, Part, measure.Fifths);
            head.Position = DiatonicOf(spelling) - BottomLine(clef);
            return head;
        }

        /// <summary>Uses the file's own spelling, or else the one most usual in the key.</summary>
        internal static Spelling SpellingOf(Note note, Part part, int fifths)
        {
            int written = note.Pitch + part.WrittenTranspose;
            if (note.Spelling is Spelling given && given.Pitch == written) return given;
            // Along the circle of fifths, take the name from three steps flatter to eight steps sharper than the key.
            int low = fifths - 3;
            int place = low + Mod(written % 12 * 7 - low, 12);
            int letter = Mod(place + 1, 7), alter = (int)Math.Floor((place + 1) / 7.0);
            return new Spelling("FCGDAEB"[letter], alter, (int)Math.Floor((written - alter) / 12.0) - 1);
        }

        static int Mod(int a, int n) => (a % n + n) % n;

        /// <summary>Counts white keys, with C0 as 0. Middle C is 28.</summary>
        static int DiatonicOf(Spelling s) => s.Octave * 7 + "CDEFGAB".IndexOf(s.Step);

        static int BottomLine(ClefChange clef) =>
            (clef.Sign == 'F' ? 24 : clef.Sign == 'C' ? 28 : clef.Sign == 'P' ? 32 : 32) - 2 * ((clef.Sign == 'P' ? 2 : clef.Line) - 1);

        ClefChange ClefAt(int tick, int staff)
        {
            ClefChange result = null;
            foreach (ClefChange clef in Part.Clefs)
                if (clef.Staff == staff && clef.Tick <= tick && (result == null || clef.Tick >= result.Tick)) result = clef;
            return result ?? (Part.IsPercussion ? new ClefChange { Sign = 'P' } : new ClefChange());
        }

        static bool IsCymbal(int drum) => drum == 37 || drum == 42 || drum == 44 || drum == 46 || drum == 49 || drum >= 51 && drum <= 59 && drum != 54 && drum != 56 && drum != 58;

        static int DrumPosition(int drum)
        {
            switch (drum)
            {
                case 35: case 36: return 31; // Bass drum
                case 44: return 29; // Hi-hat pedal
                case 41: return 33;
                case 43: return 33;
                case 45: return 34;
                case 47: return 36;
                case 48: return 37;
                case 50: return 37;
                case 42: case 46: return 39; // Hi-hat
                case 51: case 53: case 59: return 38; // Ride
                case 49: case 52: case 55: case 57: return 40; // Crash
                default: return 35; // Snare and the rest
            }
        }

        void AddAccidentals(Measure measure, List<Beat> beats)
        {
            if (Part.IsPercussion) return;
            var inForce = new Dictionary<int, int>();
            foreach (Beat beat in beats)
            {
                foreach (Head head in beat.Heads)
                {
                    Spelling spelling = SpellingOf(head.Note, Part, measure.Fifths);
                    int place = DiatonicOf(spelling);
                    int expected = inForce.TryGetValue(place, out int alter) ? alter : KeyAlter(spelling.Step, measure.Fifths);
                    // A tied note keeps its accidental over the barline without printing it again.
                    if (spelling.Alter == expected || head.Note.TiedFromPrevious) continue;
                    head.Accidental = spelling.Alter;
                    inForce[place] = spelling.Alter;
                }
            }
        }

        internal static int KeyAlter(char step, int fifths)
        {
            int place = "FCGDAEB".IndexOf(step);
            return fifths > 0 && place < fifths ? 1 : fifths < 0 && 6 - place < -fifths ? -1 : 0;
        }

        // ---- Rhythm ----

        static NoteValue Nearest(int duration)
        {
            NoteValue best = new NoteValue(4);
            double error = double.MaxValue;
            for (int denominator = 1; denominator <= 64; denominator *= 2)
                for (int kind = 0; kind < 3; kind++)
                {
                    NoteValue value = kind == 2 ? new NoteValue(denominator, 0, 3, 2) : new NoteValue(denominator, kind);
                    double e = Math.Abs(Math.Log(Math.Max(1, duration) / value.Ticks)) + kind * 0.01;
                    if (e < error) (best, error) = (value, e);
                }
            return best;
        }

        /// <summary>Where in a full measure this is. A pickup is the end of one.</summary>
        static int InMeasure(Measure measure, int tick)
        {
            int full = Quarter * 4 / measure.BeatUnit * measure.Beats;
            return tick - measure.Start + (measure.IsPickup ? Math.Max(0, full - measure.Length) : 0);
        }

        static void MakeBeams(Measure measure, List<Beat> line)
        {
            int beat = MidiNotation.IsCompound(measure) ? Quarter * 12 / measure.BeatUnit : Quarter;
            bool fourFour = measure.Beats == 4 && measure.BeatUnit == 4;
            var group = new List<Beat>();
            int span = -1;

            void Close()
            {
                if (group.Count > 1)
                {
                    foreach (Beat b in group) b.Beam = group;
                    if (!group[0].SharesStaff)
                    {
                        // The note furthest from the middle line decides for all.
                        int low = group.Min(b => b.Heads[0].Position), high = group.Max(b => b.Heads[b.Heads.Count - 1].Position);
                        foreach (Beat b in group) b.StemUp = low + high < 8;
                    }
                }
                group = new List<Beat>();
            }

            // Plain eighths in 4/4 are joined in fours, everything else beat by beat.
            var plain = new HashSet<int>(line.GroupBy(b => InMeasure(measure, b.Start) / (Quarter * 2))
                .Where(g => fourFour && g.Count() == 4 && g.All(b => !b.IsRest && b.Value.Denominator == 8 && b.Value.Dots == 0 && b.Value.TupletNotes == 1))
                .Select(g => g.Key));
            foreach (Beat b in line)
            {
                int at = InMeasure(measure, b.Start), half = at / (Quarter * 2);
                int now = plain.Contains(half) ? -2 - half : at / beat;
                if (b.IsRest || b.Flags == 0 || now != span) Close();
                span = now;
                if (!b.IsRest && b.Flags > 0) group.Add(b);
            }
            Close();
        }

        static void MakeTuplets(ScoreMeasure measure, List<Beat> line)
        {
            Tuplet tuplet = null;
            double sum = 0;
            foreach (Beat beat in line)
            {
                NoteValue value = beat.Value;
                if (value.TupletNotes <= 1 || beat.FillsMeasure || (tuplet != null && tuplet.Beats[0].Value.TupletNotes != value.TupletNotes)) tuplet = null;
                if (value.TupletNotes <= 1 || beat.FillsMeasure) continue;
                if (tuplet == null)
                {
                    measure.Tuplets.Add(tuplet = new Tuplet { Number = value.TupletNotes });
                    sum = 0;
                }
                tuplet.Beats.Add(beat);
                sum += value.Ticks;
                double unit = tuplet.Beats.Min(b => Quarter * 4.0 / Math.Max(1, b.Value.Denominator)) * value.TupletSpace;
                bool small = tuplet.Beats.All(b => b.Value.Denominator >= 16);
                bool onBeat = (beat.End - measure.Source.Start + 4) % (small ? Quarter / 2 : Quarter) <= 8;
                double whole = sum / unit;
                if (onBeat && whole > 0.99 && Math.Abs(whole - Math.Round(whole)) < 0.01) tuplet = null;
            }
        }
    }
}
