using System;
using System.IO;
using System.Linq;
using NUnit.Framework;

namespace GuitarAR.Songs.Tests
{
    public class SongLibraryTests
    {
        [Test]
        public void EveryBundledSongIsCompleteAndPlayable([Values(SongShelf.Classics, SongShelf.Exercises)] SongShelf shelf)
        {
            var entries = SongLibrary.List(shelf);
            Assert.AreEqual(10, entries.Count);
            foreach (SongEntry entry in entries)
            {
                Assert.IsFalse(char.IsDigit(entry.Title[0]), entry.Title);
                Song song = entry.Load();
                Assert.IsEmpty(song.Warnings, entry.Title);
                Assert.IsNotEmpty(song.Composer, entry.Title);
                Assert.IsNotEmpty(song.Copyright, entry.Title);
                Assert.That(new PlayedSong(song).Duration, Is.InRange(10, 120), entry.Title);
                foreach (Part part in song.Parts)
                {
                    foreach (Note note in part.Notes)
                    {
                        string where = $"{entry.Title}, {part.Name}, tick {note.Start}";
                        Assert.AreEqual(note.Pitch, part.Tuning[note.String - 1] + note.Fret, where);
                        Assert.That(note.Fret, Is.InRange(0, 12), where);
                        Assert.LessOrEqual(note.End, song.Length, where);
                    }
                    // Notes and rests together must fill every bar exactly.
                    foreach (Measure m in song.Measures)
                    {
                        int filled = part.Notes.Where(n => n.Start >= m.Start && n.Start < m.End).GroupBy(n => n.Start).Sum(g => g.First().Duration)
                                     + part.Rests.Where(r => r.Start >= m.Start && r.Start < m.End).Sum(r => r.Duration);
                        Assert.AreEqual(m.Length, filled, 3, $"{entry.Title}, {part.Name}, bar at {m.Start}");
                    }
                }
            }
        }

        [Test]
        public void ListsThePlayersOwnFiles()
        {
            string folder = Path.Combine(Path.GetTempPath(), "GuitarARSongs-" + Guid.NewGuid());
            try
            {
                Assert.IsEmpty(SongLibrary.ListFolder(folder));
                Directory.CreateDirectory(Path.Combine(folder, "Band"));
                File.WriteAllBytes(Path.Combine(folder, "Band", "b song.MID"), MidiImporterTests.File(96, MidiImporterTests.Conductor, MidiImporterTests.Guitar));
                File.WriteAllText(Path.Combine(folder, "a broken one.gp5"), "nothing");
                File.WriteAllText(Path.Combine(folder, "notes.txt"), "nothing");

                var entries = SongLibrary.ListFolder(folder);
                CollectionAssert.AreEqual(new[] { "a broken one", "b song" }, entries.Select(e => e.Title));
                Assert.Throws<SongImportException>(() => entries[0].Load());
                Assert.AreEqual("b song", entries[1].Load().Title);
                Directory.Delete(folder, true);
                Assert.Throws<SongImportException>(() => entries[1].Load());
            }
            finally
            {
                if (Directory.Exists(folder)) Directory.Delete(folder, true);
            }
        }
    }
}
