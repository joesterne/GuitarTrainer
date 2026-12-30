using System;
using System.Collections.Generic;
using System.Linq;
using GuitarAR.Songs;
using NUnit.Framework;

namespace GuitarAR.Modes.SheetMusic.Tests
{
    public class ScoreTests
    {
        const int Q = Song.TicksPerQuarter;

        static Song MakeSong(int bars, int fifths = 0, SongFormat format = SongFormat.MusicXml, int beats = 4, int unit = 4)
        {
            var song = new Song { Title = "Test", Format = format };
            song.Tempos.Add(new TempoChange(0, 100));
            int length = Q * 4 / unit * beats;
            for (int i = 0; i < bars; i++) song.Measures.Add(new Measure { Start = i * length, Length = length, Beats = beats, BeatUnit = unit, Fifths = fifths });
            var part = new Part { Name = "Guitar" };
            part.Clefs.Add(new ClefChange());
            song.Parts.Add(part);
            return song;
        }

        static Note Add(Song song, double quarter, double length, int pitch, NoteValue? value = null)
        {
            var note = new Note { Start = (int)Math.Round(quarter * Q), Duration = (int)Math.Round(length * Q), Pitch = pitch, Value = value };
            song.Parts[0].Notes.Add(note);
            return note;
        }

        static List<Head> Heads(Song song) => new Score(song, song.Parts[0]).Measures.SelectMany(m => m.Beats).SelectMany(b => b.Heads).ToList();

        [Test]
        public void NotesSitOnTheRightLines()
        {
            Song song = MakeSong(2);
            // E4 is the bottom line of the treble clef, F5 the top one, and middle C one line below.
            foreach (var (at, pitch) in new[] { (0, 64), (1, 77), (2, 60), (3, 71) }) Add(song, at, 1, pitch, new NoteValue(4));
            CollectionAssert.AreEqual(new[] { 0, 8, -2, 4 }, Heads(song).Select(h => h.Position));

            song.Parts[0].Clefs[0] = new ClefChange { Sign = 'F', Line = 4 };
            CollectionAssert.AreEqual(new[] { 12, 20, 10, 16 }, Heads(song).Select(h => h.Position));

            // A guitar is written an octave higher than it sounds, so its low E is under the treble staff.
            song.Parts[0].Clefs[0] = new ClefChange();
            song.Parts[0].WrittenTranspose = 12;
            song.Parts[0].Notes[0].Pitch = 40;
            Assert.AreEqual(-7, Heads(song)[0].Position);
        }

        [Test]
        public void AccidentalsLastForTheBar()
        {
            Song song = MakeSong(2, 1); // G major, so F is sharp
            var quarter = new NoteValue(4);
            foreach (var (at, pitch) in new[] { (0, 66), (1, 65), (2, 65), (3, 66), (4, 65), (5, 77) }) Add(song, at, 1, pitch, quarter);
            CollectionAssert.AreEqual(new int?[] { null, 0, null, 1, 0, 0 }, Heads(song).Select(h => h.Accidental));

            song = MakeSong(2);
            Add(song, 3, 1, 66, quarter);
            Add(song, 4, 1, 66, quarter).TiedFromPrevious = true;
            Add(song, 5, 1, 66, quarter);
            CollectionAssert.AreEqual(new int?[] { 1, null, 1 }, Heads(song).Select(h => h.Accidental));
        }

        [Test]
        public void UnspelledNotesAreNamedAsUsualInTheKey()
        {
            string Name(int pitch, int fifths)
            {
                Spelling s = Score.SpellingOf(new Note { Pitch = pitch }, new Part(), fifths);
                Assert.AreEqual(pitch, s.Pitch);
                return s.Step + (s.Alter == 0 ? "" : s.Alter > 0 ? "#" : "b") + s.Octave;
            }
            Assert.AreEqual("C#4", Name(61, -1), "leading note of D minor");
            Assert.AreEqual("G#4", Name(68, 0), "leading note of A minor");
            Assert.AreEqual("Bb4", Name(70, -1));
            Assert.AreEqual("Eb4", Name(63, -3));
            Assert.AreEqual("D#4", Name(63, 4));
            Assert.AreEqual("Cb4", Name(59, -7), "the octave belongs to the letter");
            Assert.AreEqual("B#3", Name(60, 7));
        }

        [Test]
        public void BeamsAndStems()
        {
            Song song = MakeSong(1);
            for (int i = 0; i < 4; i++) Add(song, i * 0.5, 0.5, 64, new NoteValue(8));
            for (int i = 0; i < 4; i++) Add(song, 2 + i * 0.25, 0.25, 79, new NoteValue(16));
            Add(song, 3, 0.5, 79, new NoteValue(8));
            Add(song, 3.5, 0.5, 64, new NoteValue(8));
            List<Beat> beats = new Score(song, song.Parts[0]).Measures[0].Beats;
            CollectionAssert.AreEqual(new[] { 4, 4, 4, 4, 4, 4, 4, 4, 2, 2 }, beats.Select(b => b.Beam.Count));
            Assert.IsTrue(beats.Take(4).All(b => b.StemUp), "low notes point up");
            Assert.IsTrue(beats.Skip(4).Take(4).All(b => !b.StemUp), "high notes point down");
            Assert.AreEqual(beats[8].StemUp, beats[9].StemUp, "a beam has one direction");
        }

        [Test]
        public void SloppyMidiBecomesCleanNotation()
        {
            Song song = MakeSong(2, 0, SongFormat.Midi);
            // Four quarters played unevenly and let go early, then two eighths, and a note held over the barline.
            foreach (var (at, length) in new[] { (0.02, 0.8), (0.97, 0.85), (2.03, 0.4), (2.52, 0.4), (3.01, 1.98) }) Add(song, at, length, 60);
            var notes = new List<Note>();
            var rests = new List<Rest>();
            MidiNotation.Write(song, song.Parts[0], notes, rests);
            CollectionAssert.AreEqual(new[] { 0, 1, 2, 2.5, 3, 4 }, notes.Select(n => n.Start / (double)Q));
            CollectionAssert.AreEqual(new[] { 4, 4, 8, 8, 4, 4 }, notes.Select(n => n.Value.Value.Denominator));
            Assert.IsTrue(notes[5].TiedFromPrevious);
            Assert.AreEqual(5 * Q, rests[0].Start);
        }

        [Test]
        public void MidiTripletsAreFound()
        {
            Song song = MakeSong(1, 0, SongFormat.Midi);
            foreach (double at in new[] { 0, 0.34, 0.66, 1, 1.5, 2.01, 2.68, 3 }) Add(song, at, 0.3, 60);
            var notes = new List<Note>();
            MidiNotation.Write(song, song.Parts[0], notes, new List<Rest>());
            CollectionAssert.AreEqual(new[] { 3, 3, 3, 1, 1, 3, 3, 1 }, notes.Select(n => n.Value.Value.TupletNotes));
            Assert.AreEqual(4, notes[5].Value.Value.Denominator);
        }

        [TestCase(4, 4)]
        [TestCase(3, 4)]
        [TestCase(6, 8)]
        [TestCase(7, 8)]
        public void EveryMidiBarIsFilledExactly(int beats, int unit)
        {
            var random = new Random(beats * 10 + unit);
            for (int round = 0; round < 40; round++)
            {
                Song song = MakeSong(6, 0, SongFormat.Midi, beats, unit);
                double end = song.Length / (double)Q;
                for (double at = random.NextDouble() * 2; at < end - 0.1; at += random.NextDouble() * 1.5 + 0.05)
                    Add(song, at, random.NextDouble() * 3 + 0.05, 50 + random.Next(20));
                var notes = new List<Note>();
                var rests = new List<Rest>();
                MidiNotation.Write(song, song.Parts[0], notes, rests);

                int now = 0;
                foreach (var (start, duration) in notes.Select(n => (n.Start, n.Duration)).Concat(rests.Select(r => (r.Start, r.Duration))).Distinct().OrderBy(p => p.Start))
                {
                    Assert.AreEqual(now, start, 3, "no gaps and no overlaps");
                    Measure measure = song.Measures[song.MeasureIndexAt(start)];
                    Assert.LessOrEqual(start + duration, measure.End + 3, "nothing crosses a barline");
                    now = start + duration;
                }
                Assert.AreEqual(song.Length, now, 3);
            }
        }
    }
}
