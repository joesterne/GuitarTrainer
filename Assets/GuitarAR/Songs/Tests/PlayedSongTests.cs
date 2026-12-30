using System.Linq;
using NUnit.Framework;

namespace GuitarAR.Songs.Tests
{
    public class PlayedSongTests
    {
        const int Bar = Song.TicksPerQuarter * 4;

        static Song Bars(int count)
        {
            var song = new Song();
            for (int i = 0; i < count; i++) song.Measures.Add(new Measure { Start = i * Bar, Length = Bar });
            song.Tempos.Add(new TempoChange(0, 120));
            return song;
        }

        static string Order(Song song) => string.Join(" ", new PlayedSong(song).Bars.Select(b => b.Measure + 1));

        [Test]
        public void PlaysRepeatsWithEndings()
        {
            Song song = Bars(5);
            song.Measures[1].RepeatStart = true;
            song.Measures[2].Endings = 1;
            song.Measures[2].RepeatPlays = 2;
            song.Measures[3].Endings = 2;
            Assert.AreEqual("1 2 3 2 4 5", Order(song));
        }

        [Test]
        public void RepeatsAsOftenAsWritten()
        {
            Song song = Bars(2);
            song.Measures[0].RepeatPlays = 3;
            Assert.AreEqual("1 1 1 2", Order(song));
        }

        [Test]
        public void FollowsDaCapoAlFine()
        {
            Song song = Bars(3);
            song.Measures[1].Marks = MeasureMarks.Fine;
            song.Measures[2].Jump = Jump.DaCapo;
            Assert.AreEqual("1 2 3 1 2", Order(song));
        }

        [Test]
        public void FollowsDalSegnoAlCoda()
        {
            Song song = Bars(5);
            song.Measures[1].Marks = MeasureMarks.Segno;
            song.Measures[2].Marks = MeasureMarks.ToCoda;
            song.Measures[3].Jump = Jump.DalSegno;
            song.Measures[4].Marks = MeasureMarks.Coda;
            Assert.AreEqual("1 2 3 4 2 3 5", Order(song));
        }

        [Test]
        public void CountsSecondsThroughRepeatsAndTempoChanges()
        {
            Song song = Bars(2);
            song.Measures[1].RepeatPlays = 2;
            song.Tempos.Add(new TempoChange(Bar + Bar / 2, 60));
            var part = new Part();
            part.Notes.Add(new Note { Start = Bar + Bar / 2, Duration = Song.TicksPerQuarter, Pitch = 64 });
            song.Parts.Add(part);

            var played = new PlayedSong(song);
            Assert.AreEqual(10.0, played.Duration, 1e-6, "2 + 3 seconds, twice");
            var notes = played.Notes(part);
            CollectionAssert.AreEqual(new[] { 3.0, 8.0 }, notes.Select(n => System.Math.Round(n.Seconds, 6)));
            Assert.AreEqual(1.0, notes[0].Duration, 1e-6);
        }

        [Test]
        public void JoinsTiedNotes()
        {
            var part = new Part();
            part.Notes.Add(new Note { Start = 0, Duration = 100, Pitch = 60 });
            part.Notes.Add(new Note { Start = 100, Duration = 50, Pitch = 60, TiedFromPrevious = true });
            part.Notes.Add(new Note { Start = 150, Duration = 50, Pitch = 60 });
            CollectionAssert.AreEqual(new[] { 150, 50 }, part.StruckNotes().Select(n => n.Duration));
            Assert.AreEqual(100, part.Notes[0].Duration, "the written notes stay as they are");
        }
    }

    public class FretFinderTests
    {
        static Part Guitar(int capo, params int[][] chords)
        {
            var part = new Part { Capo = capo };
            part.Tuning.AddRange(FretFinder.StandardTuning);
            for (int i = 0; i < chords.Length; i++)
                foreach (int pitch in chords[i]) part.Notes.Add(new Note { Start = i * 100, Duration = 100, Pitch = pitch });
            return part;
        }

        [Test]
        public void FindsTheOpenCChord()
        {
            Part part = Guitar(0, new[] { 48, 52, 55, 60, 64 });
            Assert.IsTrue(FretFinder.FillIn(part));
            Assert.AreEqual("5/3 4/2 3/0 2/1 1/0", string.Join(" ", part.Notes.Select(n => $"{n.String}/{n.Fret}")));
        }

        [Test]
        public void EveryChoiceSoundsRightAndUsesEachStringOnce()
        {
            Part part = Guitar(2, new[] { 45, 52, 57 }, new[] { 76 }, new[] { 50, 57, 62, 66 }, new[] { 72, 76 });
            FretFinder.FillIn(part);
            foreach (Note note in part.Notes)
            {
                Assert.Greater(note.String, 0);
                Assert.AreEqual(note.Pitch, part.Tuning[note.String - 1] + part.Capo + note.Fret);
            }
            foreach (var chord in part.Notes.GroupBy(n => n.Start)) Assert.AreEqual(chord.Count(), chord.Select(n => n.String).Distinct().Count());
        }

        [Test]
        public void KeepsGivenPositionsAndLeavesImpossibleNotesOut()
        {
            Part part = Guitar(0, new[] { 64 }, new[] { 30 });
            part.Notes[0].String = 3;
            part.Notes[0].Fret = 9;
            FretFinder.FillIn(part);
            Assert.AreEqual(3, part.Notes[0].String);
            Assert.IsFalse(part.Notes[0].PositionIsGuess);
            Assert.AreEqual(0, part.Notes[1].String);
        }
    }
}
