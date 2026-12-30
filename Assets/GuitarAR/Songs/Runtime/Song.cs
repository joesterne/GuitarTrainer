using System;
using System.Collections.Generic;
using System.Linq;

namespace GuitarAR.Songs
{
    /// <summary>
    /// A piece of music with every part the file contained, whatever format it came from.
    /// All times are in ticks from the start of the written music, <see cref="TicksPerQuarter"/> to a
    /// quarter note. Repeats are not written out: see <see cref="PlayedSong"/> for the order and the
    /// seconds in which it is really played.
    /// </summary>
    public sealed class Song
    {
        /// <summary>Divides evenly by triplets, quintuplets and septuplets, down to 128th notes.</summary>
        public const int TicksPerQuarter = 10080;

        public string Title = "", Subtitle = "", Artist = "", Composer = "", Lyricist = "", Album = "", Copyright = "";
        public SongFormat Format;

        public readonly List<Measure> Measures = new List<Measure>();
        /// <summary>Sorted by tick. There is always one at tick 0.</summary>
        public readonly List<TempoChange> Tempos = new List<TempoChange>();
        public readonly List<Part> Parts = new List<Part>();
        /// <summary>Things the player should know about how the file was read, in plain words.</summary>
        public readonly List<string> Warnings = new List<string>();

        /// <summary>Length of the written music, without repeats.</summary>
        public int Length => Measures.Count == 0 ? 0 : Measures[Measures.Count - 1].End;

        /// <summary>
        /// The part a guitarist most likely wants to learn: the first with six or more strings, then the
        /// first with a guitar sound, then any with strings, then anything that isn't drums. Can be null.
        /// </summary>
        public Part GuitarPart =>
            Parts.FirstOrDefault(p => p.IsFretted && p.Tuning.Count >= 6 && p.Notes.Count > 0)
            ?? Parts.FirstOrDefault(p => !p.IsPercussion && p.Program >= 24 && p.Program <= 31 && p.Notes.Count > 0)
            ?? Parts.FirstOrDefault(p => p.IsFretted && p.Notes.Count > 0)
            ?? Parts.FirstOrDefault(p => !p.IsPercussion && p.Notes.Count > 0);

        public int MeasureIndexAt(int tick)
        {
            int low = 0, high = Measures.Count - 1;
            while (low < high)
            {
                int middle = (low + high + 1) / 2;
                if (Measures[middle].Start <= tick) low = middle;
                else high = middle - 1;
            }
            return low;
        }
    }

    public enum SongFormat { MusicXml, Midi, GuitarPro }

    public sealed class Measure
    {
        public int Start, Length;
        public int End => Start + Length;
        /// <summary>The time signature, such as 6 and 8.</summary>
        public int Beats = 4, BeatUnit = 4;
        /// <summary>Key signature: sharps if positive, flats if negative.</summary>
        public int Fifths;
        public bool IsMinor;
        /// <summary>A partial measure before the first full one.</summary>
        public bool IsPickup;
        /// <summary>Name of the section that starts here, such as "Chorus". Null if none does.</summary>
        public string Section;
        /// <summary>Written straight, meant to be swung. Times in this model are always as written.</summary>
        public Swing Swing;

        public bool RepeatStart;
        /// <summary>How many times the repeat that ends here is played in all. 0 if no repeat ends here.</summary>
        public int RepeatPlays;
        /// <summary>Bit 0 means this measure is played the first time through the repeat, and so on. 0 means always.</summary>
        public int Endings;
        public MeasureMarks Marks;
        /// <summary>Where to go when this measure has been played.</summary>
        public Jump Jump;
    }

    public enum Swing { None, Eighths, Sixteenths }

    [Flags]
    public enum MeasureMarks
    {
        None = 0,
        /// <summary>At the start of the measure.</summary>
        Segno = 1, SegnoSegno = 2, Coda = 4, DoubleCoda = 8,
        /// <summary>At the end of the measure. They only count after a jump back.</summary>
        Fine = 16, ToCoda = 32, ToDoubleCoda = 64
    }

    public enum Jump { None, DaCapo, DalSegno, DalSegnoSegno }

    public readonly struct TempoChange
    {
        public TempoChange(int tick, double quartersPerMinute)
        {
            Tick = tick;
            QuartersPerMinute = quartersPerMinute;
        }

        public int Tick { get; }
        public double QuartersPerMinute { get; }
        public double SecondsPerTick => 60.0 / (QuartersPerMinute * Song.TicksPerQuarter);
    }

    /// <summary>One instrument or voice.</summary>
    public sealed class Part
    {
        public string Name = "";
        /// <summary>General MIDI sound, 0 to 127. It has no meaning for percussion.</summary>
        public int Program;
        public bool IsPercussion;
        /// <summary>The file's own mix: volume from 0 to 1, and pan from -1 (left) to 1 (right).</summary>
        public float Volume = 0.8f, Pan;

        /// <summary>
        /// MIDI pitch of each open string without the capo. The first is string 1, the thinnest.
        /// Empty if the instrument has no frets.
        /// </summary>
        public readonly List<int> Tuning = new List<int>();
        /// <summary>Frets in this part count from the capo, as guitarists read them.</summary>
        public int Capo;
        public bool IsFretted => Tuning.Count > 0 && !IsPercussion;

        /// <summary>
        /// How much higher the music is written than it sounds, in semitones: 12 for a guitar in
        /// Guitar Pro files. <see cref="Note.Pitch"/> is always what sounds.
        /// </summary>
        public int WrittenTranspose;
        public int Staves = 1;

        /// <summary>Sorted by start, then from low to high.</summary>
        public readonly List<Note> Notes = new List<Note>();
        /// <summary>Rests as written. Empty for MIDI files, which have no notation.</summary>
        public readonly List<Rest> Rests = new List<Rest>();
        public readonly List<ChordMark> Chords = new List<ChordMark>();
        public readonly List<Lyric> Lyrics = new List<Lyric>();
        public readonly List<ClefChange> Clefs = new List<ClefChange>();
        /// <summary>Changes of sound after the start.</summary>
        public readonly List<ProgramChange> ProgramChanges = new List<ProgramChange>();

        /// <summary>
        /// The notes as they are struck, with tied notes joined into one. Use this for playing and
        /// for judging the player, and <see cref="Notes"/> for drawing.
        /// </summary>
        public List<Note> StruckNotes()
        {
            var result = new List<Note>(Notes.Count);
            var ringing = new Dictionary<(int pitch, int staff), Note>();
            foreach (Note note in Notes)
            {
                var key = (note.Pitch, note.Staff);
                if (note.TiedFromPrevious && ringing.TryGetValue(key, out Note held) && Math.Abs(held.End - note.Start) <= 4)
                {
                    held.Duration = note.End - held.Start;
                    continue;
                }
                Note copy = note.Clone();
                result.Add(copy);
                if (!note.IsGrace) ringing[key] = copy;
            }
            return result;
        }
    }

    public sealed class Note
    {
        /// <summary>A grace note has no duration, and starts with the note it decorates. Play it just before.</summary>
        public int Start, Duration;
        public int End => Start + Duration;
        public bool IsGrace;

        /// <summary>The MIDI pitch that sounds, capo included. For percussion, the General MIDI drum.</summary>
        public int Pitch;
        /// <summary>How the note is spelled on the page, if the file says so.</summary>
        public Spelling? Spelling;
        /// <summary>1 to 127.</summary>
        public int Velocity = 80;

        /// <summary>1 is the thinnest string. 0 means there is no position, because the note can't be played there.</summary>
        public int String;
        public int Fret;
        /// <summary>True if the app chose the string and fret, because the file didn't say.</summary>
        public bool PositionIsGuess;
        /// <summary>Fretting finger if the file says so: 1 index to 4 little, 5 thumb. 0 is unknown.</summary>
        public int LeftFinger;

        public bool TiedFromPrevious;
        /// <summary>The written note value. Null for MIDI files.</summary>
        public NoteValue? Value;
        /// <summary>Both count from 1.</summary>
        public int Voice = 1, Staff = 1;
        public Technique Techniques;
        /// <summary>The shape of a bend. Null if there is none.</summary>
        public List<BendPoint> Bend;

        public Note Clone() => (Note)MemberwiseClone();
    }

    [Flags]
    public enum Technique
    {
        None = 0,
        /// <summary>The next note on the string is hammered on or pulled off, not picked.</summary>
        HammerOrPullToNext = 1,
        SlideToNext = 2, SlideIn = 4, SlideOut = 8,
        Vibrato = 16, PalmMute = 32,
        /// <summary>A muted, percussive X note.</summary>
        Dead = 64,
        /// <summary>A quiet note in brackets.</summary>
        Ghost = 128,
        LetRing = 256, Harmonic = 512, Staccato = 1024, Accent = 2048, Tapped = 4096, Trill = 8192,
        TremoloPicking = 16384, StrumDown = 32768, StrumUp = 65536
    }

    public readonly struct Spelling
    {
        public Spelling(char step, int alter, int octave)
        {
            Step = step;
            Alter = alter;
            Octave = octave;
        }

        /// <summary>A to G.</summary>
        public char Step { get; }
        /// <summary>1 for sharp, -1 for flat.</summary>
        public int Alter { get; }
        /// <summary>Octave 4 starts at middle C. This is the written octave.</summary>
        public int Octave { get; }

        public int Pitch => (Octave + 1) * 12 + "C D EF G A B".IndexOf(Step) + Alter;
    }

    public readonly struct NoteValue
    {
        public NoteValue(int denominator, int dots = 0, int tupletNotes = 1, int tupletSpace = 1)
        {
            Denominator = denominator;
            Dots = dots;
            TupletNotes = tupletNotes;
            TupletSpace = tupletSpace;
        }

        /// <summary>1 whole, 2 half, 4 quarter, 8 eighth and so on. 0 is a double whole.</summary>
        public int Denominator { get; }
        public int Dots { get; }
        /// <summary>For a triplet, 3 notes in the space of 2.</summary>
        public int TupletNotes { get; }
        public int TupletSpace { get; }

        public double Ticks
        {
            get
            {
                double plain = Denominator == 0 ? Song.TicksPerQuarter * 8.0 : Song.TicksPerQuarter * 4.0 / Denominator;
                return plain * (2.0 - Math.Pow(0.5, Dots)) * TupletSpace / TupletNotes;
            }
        }
    }

    public readonly struct BendPoint
    {
        public BendPoint(float position, float semitones)
        {
            Position = position;
            Semitones = semitones;
        }

        /// <summary>0 at the start of the note, 1 at its end.</summary>
        public float Position { get; }
        public float Semitones { get; }
    }

    public sealed class Rest
    {
        public int Start, Duration, Voice = 1, Staff = 1;
        public NoteValue? Value;
    }

    public sealed class ChordMark
    {
        public int Tick;
        public string Name = "";
        /// <summary>
        /// The shape, if the file shows one: a fret for each string from the thinnest, counted from the
        /// capo, with -1 for strings that aren't played. Otherwise null.
        /// </summary>
        public int[] Frets;
    }

    public sealed class Lyric
    {
        public int Tick;
        public string Text = "";
        /// <summary>True if the word goes on in the next syllable.</summary>
        public bool Hyphen;
        public int Verse = 1;
    }

    public sealed class ClefChange
    {
        public int Tick, Staff = 1;
        /// <summary>G, F, C, or P for percussion.</summary>
        public char Sign = 'G';
        /// <summary>Staff line that the sign sits on, counted from the bottom.</summary>
        public int Line = 2;
    }

    public readonly struct ProgramChange
    {
        public ProgramChange(int tick, int program)
        {
            Tick = tick;
            Program = program;
        }

        public int Tick { get; }
        public int Program { get; }
    }
}
