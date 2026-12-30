using System;
using System.Collections.Generic;
using System.Linq;

namespace GuitarAR.Modes.Chords
{
    public enum ChordType { Major, Minor, Seventh, MajorSeventh, MinorSeventh, Sus2, Sus4, Power, Diminished, Augmented }

    /// <summary>A chord as music theory defines it: a root note and the notes above it.</summary>
    public readonly struct Chord
    {
        public static readonly IReadOnlyList<string> RootNames =
            new[] { "C", "C#", "D", "Eb", "E", "F", "F#", "G", "Ab", "A", "Bb", "B" };

        // Each note as (semitones above the root, letters above the root). The letters decide the spelling.
        static readonly (int semitones, int letters)[][] Intervals =
        {
            new[] { (0, 0), (4, 2), (7, 4) }, new[] { (0, 0), (3, 2), (7, 4) },
            new[] { (0, 0), (4, 2), (7, 4), (10, 6) }, new[] { (0, 0), (4, 2), (7, 4), (11, 6) },
            new[] { (0, 0), (3, 2), (7, 4), (10, 6) }, new[] { (0, 0), (2, 1), (7, 4) },
            new[] { (0, 0), (5, 3), (7, 4) }, new[] { (0, 0), (7, 4) },
            new[] { (0, 0), (3, 2), (6, 4) }, new[] { (0, 0), (4, 2), (8, 4) }
        };

        static readonly string[] TypeNames =
            { "major", "minor", "7", "major 7", "minor 7", "sus2", "sus4", "5 (power chord)", "diminished", "augmented" };

        const string Letters = "CDEFGAB";
        static readonly int[] LetterPitches = { 0, 2, 4, 5, 7, 9, 11 };

        /// <summary>Semitones above C, 0 to 11.</summary>
        public readonly int Root;
        public readonly ChordType Type;

        public Chord(int root, ChordType type)
        {
            Root = root;
            Type = type;
        }

        public string Name => Type == ChordType.Seventh || Type == ChordType.Power
            ? RootNames[Root] + TypeNames[(int)Type]
            : RootNames[Root] + " " + TypeNames[(int)Type];

        /// <summary>The chord's notes as semitones above C, 0 to 11, starting with the root.</summary>
        public int[] Pitches
        {
            get
            {
                int root = Root;
                return Intervals[(int)Type].Select(i => (root + i.semitones) % 12).ToArray();
            }
        }

        /// <summary>The chord's notes by name, spelled the way sheet music does.</summary>
        public string[] NoteNames
        {
            get
            {
                int root = Root, first = Letters.IndexOf(RootNames[Root][0]);
                return Intervals[(int)Type].Select(i =>
                {
                    int letter = (first + i.letters) % 7;
                    int off = ((root + i.semitones - LetterPitches[letter]) % 12 + 18) % 12 - 6;
                    return Letters[letter] + (off < 0 ? new string('b', -off) : off == 2 ? "##" : new string('#', off));
                }).ToArray();
            }
        }
    }

    /// <summary>One way of playing a chord on a six-string guitar in standard tuning.</summary>
    public sealed class ChordVoicing
    {
        /// <summary>Semitones above C of the open strings, thinnest first.</summary>
        static readonly int[] OpenStrings = { 4, 11, 7, 2, 9, 4 };

        readonly FretNote[] _notes;

        /// <summary>One entry per string, string 1 (the thinnest) first.</summary>
        public IReadOnlyList<FretNote> Notes => _notes;

        /// <summary>The lowest and highest frets that a finger presses.</summary>
        public int LowestFret { get; }
        public int HighestFret { get; }

        /// <param name="frets">Thickest string first, x for a string that isn't played, 0 for an open one.</param>
        /// <param name="fingers">Thickest string first, 1 for the index finger to 4 for the little finger.</param>
        /// <param name="up">Frets to move every pressed string up the neck.</param>
        internal ChordVoicing(string frets, string fingers, int up = 0)
        {
            _notes = new FretNote[6];
            for (int i = 0; i < 6; i++)
            {
                int stringNumber = 6 - i;
                _notes[stringNumber - 1] = frets[i] == 'x' ? FretNote.Mute(stringNumber)
                    : frets[i] == '0' ? new FretNote(stringNumber, 0)
                    : new FretNote(stringNumber, frets[i] - '0' + up, (Finger)(fingers[i] - '0'));
            }
            FretNote[] pressed = _notes.Where(n => n.Finger != null).ToArray();
            LowestFret = pressed.Min(n => n.Fret);
            HighestFret = pressed.Max(n => n.Fret);
        }

        public static int PitchOf(FretNote note) => (OpenStrings[note.String - 1] + note.Fret) % 12;

        public IEnumerable<FretNote> PressedBy(Finger finger) => _notes.Where(n => n.Finger == finger);
    }

    /// <summary>Every chord in the library, easiest or lowest on the neck first.</summary>
    public static class ChordShapes
    {
        static readonly Dictionary<(int, ChordType), List<ChordVoicing>> All = Build();

        public static IReadOnlyList<ChordVoicing> For(Chord chord) => All[(chord.Root, chord.Type)];

        static Dictionary<(int, ChordType), List<ChordVoicing>> Build()
        {
            var all = new Dictionary<(int, ChordType), List<ChordVoicing>>();
            for (int root = 0; root < 12; root++)
                foreach (ChordType type in Enum.GetValues(typeof(ChordType)))
                    all[(root, type)] = new List<ChordVoicing>();

            string[] names = Chord.RootNames.ToArray();
            void Open(string root, ChordType type, string frets, string fingers) =>
                all[(Array.IndexOf(names, root), type)].Add(new ChordVoicing(frets, fingers));

            Open("C", ChordType.Major, "x32010", "x32-1-");
            Open("C", ChordType.Seventh, "x32310", "x3241-");
            Open("C", ChordType.MajorSeventh, "x32000", "x32---");
            Open("C", ChordType.Sus4, "x33011", "x34-11");
            Open("D", ChordType.Major, "xx0232", "xx-132");
            Open("D", ChordType.Minor, "xx0231", "xx-231");
            Open("D", ChordType.Seventh, "xx0212", "xx-213");
            Open("D", ChordType.MajorSeventh, "xx0222", "xx-123");
            Open("D", ChordType.MinorSeventh, "xx0211", "xx-211");
            Open("D", ChordType.Sus2, "xx0230", "xx-13-");
            Open("D", ChordType.Sus4, "xx0233", "xx-134");
            Open("D", ChordType.Power, "xx023x", "xx-13x");
            Open("D", ChordType.Diminished, "xx0131", "xx-131");
            Open("E", ChordType.Major, "022100", "-231--");
            Open("E", ChordType.Minor, "022000", "-23---");
            Open("E", ChordType.Seventh, "020100", "-2-1--");
            Open("E", ChordType.MajorSeventh, "021100", "-312--");
            Open("E", ChordType.MinorSeventh, "020000", "-2----");
            Open("E", ChordType.Sus2, "024400", "-134--");
            Open("E", ChordType.Sus4, "022200", "-234--");
            Open("E", ChordType.Power, "022xxx", "-12xxx");
            Open("E", ChordType.Augmented, "032110", "-3211-");
            Open("F", ChordType.Major, "xx3211", "xx3211");
            Open("F", ChordType.MajorSeventh, "xx3210", "xx321-");
            Open("G", ChordType.Major, "320003", "21---3");
            Open("G", ChordType.Seventh, "320001", "32---1");
            Open("G", ChordType.MajorSeventh, "320002", "32---1");
            Open("G", ChordType.Sus2, "3x0233", "2x-134");
            Open("G", ChordType.Sus4, "3x0013", "3x--14");
            Open("A", ChordType.Major, "x02220", "x-123-");
            Open("A", ChordType.Minor, "x02210", "x-231-");
            Open("A", ChordType.Seventh, "x02020", "x-2-3-");
            Open("A", ChordType.MajorSeventh, "x02120", "x-213-");
            Open("A", ChordType.MinorSeventh, "x02010", "x-2-1-");
            Open("A", ChordType.Sus2, "x02200", "x-12--");
            Open("A", ChordType.Sus4, "x02230", "x-124-");
            Open("A", ChordType.Power, "x022xx", "x-12xx");
            Open("A", ChordType.Diminished, "x0121x", "x-132x");
            Open("A", ChordType.Augmented, "x03221", "x-4231");
            Open("B", ChordType.Seventh, "x21202", "x213-4");
            Open("B", ChordType.MinorSeventh, "x20202", "x1-2-3");

            // Shapes without open strings work for every root. Written with the root at its lowest fret.
            void Movable(ChordType type, int rootString, string frets, string fingers)
            {
                int rootAt = frets[6 - rootString] - '0';
                int pitch = new[] { 4, 11, 7, 2, 9, 4 }[rootString - 1];
                for (int up = 0; up < 12; up++)
                    all[((pitch + rootAt + up) % 12, type)].Add(new ChordVoicing(frets, fingers, up));
            }

            Movable(ChordType.Major, 6, "133211", "134211");
            Movable(ChordType.Major, 5, "x13331", "x12341");
            Movable(ChordType.Minor, 6, "133111", "134111");
            Movable(ChordType.Minor, 5, "x13321", "x13421");
            Movable(ChordType.Seventh, 6, "131211", "131211");
            Movable(ChordType.Seventh, 5, "x13131", "x13141");
            Movable(ChordType.MajorSeventh, 6, "1x221x", "2x341x");
            Movable(ChordType.MajorSeventh, 5, "x13231", "x13241");
            Movable(ChordType.MinorSeventh, 6, "131111", "131111");
            Movable(ChordType.MinorSeventh, 5, "x13121", "x13121");
            Movable(ChordType.Sus2, 5, "x13311", "x13411");
            Movable(ChordType.Sus4, 6, "133311", "123411");
            Movable(ChordType.Sus4, 5, "x13341", "x12341");
            Movable(ChordType.Power, 6, "133xxx", "134xxx");
            Movable(ChordType.Power, 5, "x133xx", "x134xx");
            Movable(ChordType.Diminished, 5, "x1232x", "x1243x");
            Movable(ChordType.Diminished, 4, "xx1242", "xx1243");
            Movable(ChordType.Augmented, 5, "x3211x", "x3211x");
            Movable(ChordType.Augmented, 4, "xx3221", "xx4231");

            // Open shapes were added first and stay first. The rest go up the neck.
            foreach (var key in all.Keys.ToArray())
            {
                List<ChordVoicing> open = all[key].Where(v => v.Notes.Any(n => n.Finger == null && !n.Muted)).ToList();
                List<ChordVoicing> ordered = open.Concat(all[key].Except(open).OrderBy(v => v.HighestFret)).ToList();
                // Frets are cramped high up, and hard to reach on an acoustic guitar.
                all[key] = ordered.Where((v, i) => i == 0 || v.LowestFret <= 9).ToList();
            }
            return all;
        }
    }
}
