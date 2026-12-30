using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using NUnit.Framework;

namespace GuitarAR.Songs.Tests
{
    public class MidiImporterTests
    {
        internal static byte[] File(int division, params byte[][] tracks)
        {
            var bytes = new List<byte>();
            bytes.AddRange(Encoding.ASCII.GetBytes("MThd"));
            bytes.AddRange(new byte[] { 0, 0, 0, 6, 0, 1, 0, (byte)tracks.Length, (byte)(division >> 8), (byte)division });
            foreach (byte[] track in tracks)
            {
                bytes.AddRange(Encoding.ASCII.GetBytes("MTrk"));
                bytes.AddRange(new byte[] { 0, 0, (byte)(track.Length >> 8), (byte)track.Length });
                bytes.AddRange(track);
            }
            return bytes.ToArray();
        }

        internal static readonly byte[] Conductor =
        {
            0, 0xFF, 0x51, 3, 0x0F, 0x42, 0x40, // 60 beats a minute
            0, 0xFF, 0x58, 4, 3, 2, 24, 8, // 3/4
            0, 0xFF, 0x59, 2, 1, 0, // G major
            0, 0xFF, 0x2F, 0
        };

        internal static readonly byte[] Guitar =
        {
            0, 0xFF, 0x03, 2, (byte)'G', (byte)'t',
            0, 0xC0, 25,
            0, 0x90, 64, 100,
            96, 64, 0, // Running status, and a silent note-on instead of a note-off
            0, 67, 90,
            0x81, 0x40, 67, 0, // 192 ticks
            0, 0xFF, 0x2F, 0
        };

        static readonly byte[] Drums = { 0, 0x99, 36, 100, 96, 0x89, 36, 0, 0, 0xFF, 0x2F, 0 };

        [Test]
        public void ReadsTimingAndEveryPart()
        {
            Song song = SongImporter.Import(File(96, Conductor, Guitar, Drums), "My tune");
            Assert.AreEqual(SongFormat.Midi, song.Format);
            Assert.AreEqual(60, song.Tempos[0].QuartersPerMinute, 1e-6);
            Assert.AreEqual((3, 4, 1), (song.Measures[0].Beats, song.Measures[0].BeatUnit, song.Measures[0].Fifths));
            Assert.AreEqual(2, song.Parts.Count);
            Assert.IsTrue(song.Parts[1].IsPercussion);
            Assert.AreEqual(36, song.Parts[1].Notes[0].Pitch);

            Part guitar = song.GuitarPart;
            Assert.AreEqual(("Gt", 25), (guitar.Name, guitar.Program));
            CollectionAssert.AreEqual(new[] { 64, 67 }, guitar.Notes.Select(n => n.Pitch));
            CollectionAssert.AreEqual(new[] { 0, Song.TicksPerQuarter }, guitar.Notes.Select(n => n.Start));
            Assert.AreEqual(2 * Song.TicksPerQuarter, guitar.Notes[1].Duration);
            Assert.IsTrue(guitar.Notes.All(n => n.String > 0 && n.PositionIsGuess));
            Assert.AreEqual(1, song.Warnings.Count);
        }
    }

    public class MusicXmlImporterTests
    {
        internal const string Score = @"<?xml version=""1.0""?>
<!DOCTYPE score-partwise PUBLIC ""-//Recordare//DTD MusicXML 4.0 Partwise//EN"" ""http://www.musicxml.org/dtds/partwise.dtd"">
<score-partwise>
 <work><work-title>Test</work-title></work>
 <identification><creator type=""composer"">Someone</creator></identification>
 <part-list>
  <score-part id=""P1""><part-name>Guitar</part-name><midi-instrument id=""I1""><midi-program>26</midi-program></midi-instrument></score-part>
  <score-part id=""P2""><part-name>Piano</part-name></score-part>
 </part-list>
 <part id=""P1"">
  <measure number=""1"">
   <attributes><divisions>2</divisions><key><fifths>-1</fifths></key><time><beats>4</beats><beat-type>4</beat-type></time>
    <staff-details><staff-tuning line=""1""><tuning-step>D</tuning-step><tuning-octave>2</tuning-octave></staff-tuning>
     <staff-tuning line=""2""><tuning-step>A</tuning-step><tuning-octave>2</tuning-octave></staff-tuning>
     <staff-tuning line=""3""><tuning-step>D</tuning-step><tuning-octave>3</tuning-octave></staff-tuning>
     <staff-tuning line=""4""><tuning-step>G</tuning-step><tuning-octave>3</tuning-octave></staff-tuning>
     <staff-tuning line=""5""><tuning-step>B</tuning-step><tuning-octave>3</tuning-octave></staff-tuning>
     <staff-tuning line=""6""><tuning-step>E</tuning-step><tuning-octave>4</tuning-octave></staff-tuning></staff-details>
    <transpose><chromatic>0</chromatic><octave-change>-1</octave-change></transpose></attributes>
   <direction><sound tempo=""90""/></direction>
   <harmony><root><root-step>D</root-step></root><kind>minor</kind></harmony>
   <note><pitch><step>D</step><octave>3</octave></pitch><duration>2</duration><voice>1</voice><type>quarter</type>
    <notations><technical><string>6</string><fret>0</fret></technical></notations><lyric><syllabic>begin</syllabic><text>la</text></lyric></note>
   <note><chord/><pitch><step>A</step><octave>3</octave></pitch><duration>2</duration><voice>1</voice><type>quarter</type>
    <notations><technical><string>5</string><fret>0</fret></technical></notations></note>
   <note><rest/><duration>2</duration><voice>1</voice><type>quarter</type></note>
   <note><pitch><step>B</step><alter>-1</alter><octave>4</octave></pitch><duration>4</duration><tie type=""start""/><voice>1</voice><type>half</type></note>
   <backup><duration>8</duration></backup>
   <note><pitch><step>F</step><octave>5</octave></pitch><duration>8</duration><voice>2</voice><type>whole</type></note>
  </measure>
  <measure number=""2"">
   <note><pitch><step>B</step><alter>-1</alter><octave>4</octave></pitch><duration>8</duration><tie type=""stop""/><voice>1</voice><type>whole</type></note>
   <barline location=""right""><repeat direction=""backward""/></barline>
  </measure>
 </part>
 <part id=""P2"">
  <measure number=""1""><attributes><divisions>1</divisions></attributes><note><pitch><step>C</step><octave>4</octave></pitch><duration>4</duration><type>whole</type></note></measure>
  <measure number=""2""><note><rest measure=""yes""/><duration>4</duration></note></measure>
 </part>
</score-partwise>";

        [Test]
        public void ReadsWhatSoundsAndWhatIsWritten() => Check(SongImporter.Import(Encoding.UTF8.GetBytes(Score), "x"));

        [Test]
        public void ReadsCompressedFiles()
        {
            byte[] zip = Zip(("META-INF/container.xml", "<container><rootfiles><rootfile full-path=\"music/a.xml\"/></rootfiles></container>"),
                ("other.xml", "<nothing/>"), ("music/a.xml", Score));
            Check(SongImporter.Import(zip, "x"));
        }

        static void Check(Song song)
        {
            Assert.AreEqual(("Test", "Someone", SongFormat.MusicXml), (song.Title, song.Composer, song.Format));
            Assert.AreEqual(90, song.Tempos[0].QuartersPerMinute, 1e-6);
            Assert.AreEqual(-1, song.Measures[1].Fifths);
            Assert.AreEqual(4, new PlayedSong(song).Bars.Count);
            Assert.AreEqual(2, song.Parts.Count);
            Assert.AreEqual(60, song.Parts[1].Notes[0].Pitch);

            Part guitar = song.GuitarPart;
            Assert.AreEqual(25, guitar.Program);
            CollectionAssert.AreEqual(new[] { 64, 59, 55, 50, 45, 38 }, guitar.Tuning);
            Note low = guitar.Notes[0];
            Assert.AreEqual((38, 6, 0, false), (low.Pitch, low.String, low.Fret, low.PositionIsGuess));
            Assert.AreEqual(50, low.Spelling.Value.Pitch, "written an octave above what sounds");
            Assert.AreEqual(65, guitar.Notes.Single(n => n.Voice == 2).Pitch);
            Assert.AreEqual(Song.TicksPerQuarter * 6, guitar.StruckNotes().Single(n => n.Pitch == 58).Duration);
            Assert.AreEqual(1, guitar.Rests.Count);
            Assert.AreEqual("Dm", guitar.Chords.Single().Name);
            Assert.AreEqual(("la", true), (guitar.Lyrics.Single().Text, guitar.Lyrics.Single().Hyphen));
        }

        internal static byte[] Zip(params (string name, string text)[] files)
        {
            using var stream = new MemoryStream();
            using (var zip = new ZipArchive(stream, ZipArchiveMode.Create, true))
                foreach (var (name, text) in files)
                    using (var writer = new StreamWriter(zip.CreateEntry(name).Open())) writer.Write(text);
            return stream.ToArray();
        }
    }

    /// <summary>
    /// These files are put together here from the known layouts. They prove that the readers follow those
    /// layouts, not that every file saved by Guitar Pro can be read.
    /// </summary>
    public class GuitarProImporterTests
    {
        const string Gpif = @"<GPIF><Score><Title>Riff</Title><Artist>Me</Artist></Score>
<MasterTrack><Tracks>0 1</Tracks><Automations><Automation><Type>Tempo</Type><Bar>0</Bar><Position>0</Position><Value>140 2</Value></Automation></Automations></MasterTrack>
<Tracks>
 <Track id=""0""><Name>Lead</Name><Staves><Staff><Properties><Property name=""CapoFret""><Fret>2</Fret></Property><Property name=""Tuning""><Pitches>40 45 50 55 59 64</Pitches></Property></Properties></Staff></Staves>
  <Sounds><Sound><MIDI><Program>29</Program></MIDI></Sound></Sounds><Transpose><Chromatic>0</Chromatic><Octave>-1</Octave></Transpose></Track>
 <Track id=""1""><Name>Kit</Name><InstrumentSet><Type>drumKit</Type><Elements><Element><Articulations><Articulation><OutputMidiNumber>36</OutputMidiNumber></Articulation></Articulations></Element></Elements></InstrumentSet></Track>
</Tracks>
<MasterBars><MasterBar><Key><AccidentalCount>2</AccidentalCount><Mode>Major</Mode></Key><Time>2/4</Time><Bars>0 1</Bars><Repeat start=""true"" end=""true"" count=""3""/><Section><Letter>A</Letter><Text>Intro</Text></Section></MasterBar></MasterBars>
<Bars><Bar id=""0""><Clef>G2</Clef><Voices>0 -1 -1 -1</Voices></Bar><Bar id=""1""><Clef>Neutral</Clef><Voices>1 -1 -1 -1</Voices></Bar></Bars>
<Voices><Voice id=""0""><Beats>0 1 2</Beats></Voice><Voice id=""1""><Beats>3</Beats></Voice></Voices>
<Beats><Beat id=""0""><Rhythm ref=""0""/><Notes>0 1</Notes><Dynamic>F</Dynamic></Beat><Beat id=""1""><Rhythm ref=""1""/><Notes>2</Notes></Beat><Beat id=""2""><Rhythm ref=""1""/></Beat><Beat id=""3""><Rhythm ref=""2""/><Notes>3</Notes></Beat></Beats>
<Notes>
 <Note id=""0""><Properties><Property name=""String""><String>0</String></Property><Property name=""Fret""><Fret>3</Fret></Property><Property name=""PalmMuted""><Enable/></Property></Properties></Note>
 <Note id=""1""><Properties><Property name=""String""><String>1</String></Property><Property name=""Fret""><Fret>5</Fret></Property></Properties></Note>
 <Note id=""2""><Properties><Property name=""String""><String>5</String></Property><Property name=""Fret""><Fret>0</Fret></Property><Property name=""HopoOrigin""><Enable/></Property></Properties></Note>
 <Note id=""3""><InstrumentArticulation>0</InstrumentArticulation></Note>
</Notes>
<Rhythms><Rhythm id=""0""><NoteValue>Quarter</NoteValue></Rhythm><Rhythm id=""1""><NoteValue>Eighth</NoteValue></Rhythm><Rhythm id=""2""><NoteValue>Half</NoteValue></Rhythm></Rhythms></GPIF>";

        [Test]
        public void ReadsVersion7And8() => CheckGpif(SongImporter.Import(MusicXmlImporterTests.Zip(("VERSION", "7.0"), ("Content/score.gpif", Gpif)), "x"));

        [Test]
        public void ReadsVersion6([Values(false, true)] bool packed)
        {
            byte[] xml = Encoding.UTF8.GetBytes(Gpif);
            const int sector = 0x1000;
            int sectors = (xml.Length + sector - 1) / sector;
            var disk = new byte[(2 + sectors) * sector];
            BitConverter.GetBytes(2).CopyTo(disk, sector);
            Encoding.ASCII.GetBytes("score.gpif").CopyTo(disk, sector + 4);
            BitConverter.GetBytes(xml.Length).CopyTo(disk, sector + 0x8C);
            for (int i = 0; i < sectors; i++) BitConverter.GetBytes(2 + i).CopyTo(disk, sector + 0x94 + 4 * i);
            xml.CopyTo(disk, 2 * sector);
            byte[] plain = Encoding.ASCII.GetBytes("BCFS").Concat(disk).ToArray();
            CheckGpif(SongImporter.Import(packed ? Pack(plain) : plain, "x"));
        }

        /// <summary>Uses both kinds of block: literal bytes, and copies of what came before.</summary>
        static byte[] Pack(byte[] data)
        {
            var bits = new List<bool>();
            void Add(int value, int count, bool reversed)
            {
                for (int i = 0; i < count; i++) bits.Add((value >> (reversed ? i : count - 1 - i) & 1) != 0);
            }
            for (int i = 0; i < data.Length;)
            {
                int run = 0;
                while (i > 0 && run < 1023 && i + run < data.Length && data[i + run] == data[i - 1]) run++;
                if (run > 8)
                {
                    // Copying further than one byte back means the source must already hold the run.
                    int back = 0;
                    while (back < 1023 && back < i && data[i - 1 - back] == data[i - 1]) back++;
                    int count = Math.Min(run, back);
                    Add(1, 1, false);
                    Add(10, 4, false);
                    Add(back, 10, true);
                    Add(count, 10, true);
                    i += count;
                    continue;
                }
                int literal = Math.Min(3, data.Length - i);
                Add(0, 1, false);
                Add(literal, 2, true);
                for (int j = 0; j < literal; j++) Add(data[i++], 8, false);
            }
            var result = new byte[8 + (bits.Count + 7) / 8];
            Encoding.ASCII.GetBytes("BCFZ").CopyTo(result, 0);
            BitConverter.GetBytes(data.Length).CopyTo(result, 4);
            for (int i = 0; i < bits.Count; i++)
                if (bits[i]) result[8 + i / 8] |= (byte)(0x80 >> i % 8);
            return result;
        }

        static void CheckGpif(Song song)
        {
            Assert.AreEqual(("Riff", "Me", 140.0), (song.Title, song.Artist, song.Tempos[0].QuartersPerMinute));
            Measure measure = song.Measures.Single();
            Assert.AreEqual((2, 4, 2, "A Intro", 3), (measure.Beats, measure.BeatUnit, measure.Fifths, measure.Section, measure.RepeatPlays));
            Part guitar = song.GuitarPart;
            Assert.AreEqual(("Lead", 29, 2, 12), (guitar.Name, guitar.Program, guitar.Capo, guitar.WrittenTranspose));
            Assert.AreEqual("6/3=45 5/5=52 1/0=66", string.Join(" ", guitar.Notes.Select(n => $"{n.String}/{n.Fret}={n.Pitch}")));
            Assert.AreEqual(Technique.PalmMute, guitar.Notes[0].Techniques);
            Assert.AreEqual(Technique.HammerOrPullToNext, guitar.Notes[2].Techniques);
            Assert.AreEqual(Song.TicksPerQuarter, guitar.Notes[2].Start);
            Assert.AreEqual(1, guitar.Rests.Count);
            Assert.IsTrue(song.Parts[1].IsPercussion);
            Assert.AreEqual(36, song.Parts[1].Notes.Single().Pitch);
            Assert.IsEmpty(song.Warnings);
        }

        [Test]
        public void ReadsVersions3To5([Values(300, 406, 500, 510)] int version)
        {
            Song song = SongImporter.Import(Binary(version), "x");
            Assert.AreEqual(("Old riff", 132.0), (song.Title, song.Tempos[0].QuartersPerMinute));
            Assert.AreEqual(2, song.Measures.Count);
            Assert.AreEqual((3, 4, "Verse"), (song.Measures[0].Beats, song.Measures[0].BeatUnit, song.Measures[0].Section));
            Assert.AreEqual(2, song.Measures[1].RepeatPlays);
            Part guitar = song.GuitarPart;
            Assert.AreEqual(("Gtr", 30, 1), (guitar.Name, guitar.Program, guitar.Capo));
            CollectionAssert.AreEqual(FretFinder.StandardTuning, guitar.Tuning);
            Assert.AreEqual("6/3=44 1/12=77 6/3=44", string.Join(" ", guitar.Notes.Select(n => $"{n.String}/{n.Fret}={n.Pitch}")));
            Assert.AreEqual(2f, guitar.Notes[1].Bend.Last().Semitones);
            Assert.IsTrue(guitar.Notes[2].TiedFromPrevious);
            Assert.AreEqual(Song.TicksPerQuarter * 3, guitar.Notes[2].Start);
            Assert.AreEqual(Song.TicksPerQuarter * 4.5, guitar.Notes[2].Duration + Song.TicksPerQuarter * 1.5, "dotted half");
        }

        /// <summary>Two bars of 3/4: a dotted half with a bent note, then the low note tied over.</summary>
        internal static byte[] Binary(int version)
        {
            var b = new List<byte>();
            bool v4 = version >= 400, v5 = version >= 500, v51 = version >= 510;
            void Byte(params int[] values) { foreach (int v in values) b.Add((byte)v); }
            void Int(params int[] values) { foreach (int v in values) b.AddRange(BitConverter.GetBytes(v)); }
            void Zero(int count) => b.AddRange(new byte[count]);
            void Fixed(string text, int size) { Byte(text.Length); b.AddRange(Encoding.ASCII.GetBytes(text.PadRight(size, '\0'))); }
            void Padded(string text) { Int(text.Length + 1); Byte(text.Length); b.AddRange(Encoding.ASCII.GetBytes(text)); }

            Fixed($"FICHIER GUITAR PRO v{version / 100}.{version % 100:00}", 30);
            Padded("Old riff");
            for (int i = v5 ? 8 : 7; i > 0; i--) Padded("");
            Int(0); // Notices
            if (!v5) Byte(0); // Triplet feel
            if (v4)
            {
                Int(0);
                for (int i = 0; i < 5; i++) Int(1, 0);
            }
            if (v51) Zero(19);
            if (v5)
            {
                Zero(30);
                for (int i = 0; i < 11; i++) Padded("");
            }
            Int(132);
            if (v51) Byte(0);
            Int(0);
            if (v4) Byte(0);
            for (int i = 0; i < 64; i++)
            {
                Int(30);
                Byte(13, 8);
                Zero(6);
            }
            if (v5)
            {
                for (int i = 0; i < 19; i++) Byte(0xFF, 0xFF);
                Zero(4);
            }
            Int(2, 1); // Bars, tracks

            Byte(0x23, 3, 4);
            Padded("Verse");
            Zero(4);
            if (v5) Byte(2, 2, 2, 0, 0, 0, 0);
            Byte(0x08, v5 ? 2 : 1);
            if (v5) Byte(0, 0, 0);

            Byte(0);
            Fixed("Gtr", 40);
            Int(6, 64, 59, 55, 50, 45, 40, 0, 1, 1, 2, 24, 1);
            Zero(4);
            if (v5) Zero(45);
            if (v51)
            {
                Zero(4);
                Padded("");
                Padded("");
            }

            for (int bar = 0; bar < 2; bar++)
            {
                if (v5) Byte(0);
                Int(1);
                Byte(1, 0xFF); // Dotted half
                Byte(bar == 0 ? 0x42 : 0x02); // Strings 1 and 6, then 6
                if (bar == 0)
                {
                    Byte(0x28, 1, 12);
                    if (v5) Byte(0);
                    Byte(0x01);
                    if (v4) Byte(0);
                    Byte(1);
                    Int(100, 2, 0, 0);
                    Byte(0);
                    Int(60, 100);
                    Byte(0);
                }
                Byte(0x20, bar == 0 ? 1 : 2, 3);
                if (v5) Byte(0);
                if (!v5) continue;
                Byte(0, 0);
                Int(0); // The second voice is empty.
            }
            return b.ToArray();
        }
    }

    public class DamagedFileTests
    {
        static IEnumerable<TestCaseData> Files()
        {
            yield return new TestCaseData(MidiImporterTests.File(96, MidiImporterTests.Conductor, MidiImporterTests.Guitar)).SetName("MIDI");
            yield return new TestCaseData(Encoding.UTF8.GetBytes(MusicXmlImporterTests.Score)).SetName("MusicXML");
            foreach (int version in new[] { 300, 406, 510 }) yield return new TestCaseData(GuitarProImporterTests.Binary(version)).SetName("Guitar Pro " + version);
        }

        /// <summary>A bad file must give a message for the player, never another exception or an endless loop.</summary>
        [TestCaseSource(nameof(Files)), Timeout(60000)]
        public void NeverCrashTheApp(byte[] good)
        {
            var random = new Random(5);
            for (int i = 0; i < 300; i++)
            {
                byte[] bad = good.Take(i % 3 == 0 ? random.Next(good.Length) : good.Length).ToArray();
                for (int j = i % 4; j > 0 && bad.Length > 0; j--) bad[random.Next(bad.Length)] = (byte)random.Next(256);
                try { new PlayedSong(SongImporter.Import(bad, "x")); }
                catch (SongImportException e) { Assert.IsNotEmpty(e.Message); }
            }
        }

        [Test]
        public void SaysSoWhenItIsNotASong()
        {
            foreach (string text in new[] { "", "hello", "<html/>", "PK" })
                Assert.Throws<SongImportException>(() => SongImporter.Import(Encoding.ASCII.GetBytes(text), "x"));
        }
    }
}
