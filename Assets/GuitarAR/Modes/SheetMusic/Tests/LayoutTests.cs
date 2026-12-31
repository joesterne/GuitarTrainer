using System;
using System.Collections.Generic;
using System.Linq;
using GuitarAR.Songs;
using NUnit.Framework;
using UnityEngine;

namespace GuitarAR.Modes.SheetMusic.Tests
{
    public class LayoutTests
    {
        static IEnumerable<SongEntry> Bundled => SongLibrary.List(SongShelf.Classics).Concat(SongLibrary.List(SongShelf.Exercises));

        [Test]
        public void EveryBundledSongFitsItsPages()
        {
            foreach (SongEntry entry in Bundled)
            {
                Song song = entry.Load();
                foreach (Part part in song.Parts)
                    foreach (SheetView view in Enum.GetValues(typeof(SheetView)))
                        Check(song, new SheetLayout(song, part, view), $"{entry.Title}, {part.Name}, {view}");
            }
        }

        [Test]
        public void TabShowsEveryStruckNote()
        {
            foreach (SongEntry entry in Bundled)
            {
                Song song = entry.Load();
                Part part = song.GuitarPart;
                var layout = new SheetLayout(song, part, SheetView.Tab);
                int numbers = layout.Pages.Sum(p => p.Texts.Count(t => t.Bold && Mathf.Approximately(t.Align, 0.5f) && Mathf.Approximately(t.Size, 2.15f) && !t.Text.StartsWith("(")));
                Assert.AreEqual(part.Notes.Count(n => !n.TiedFromPrevious && n.String > 0 && !n.IsGrace), numbers, entry.Title);
            }
        }

        [Test]
        public void MusicIsLargeEnoughToRead()
        {
            // A staff space should cover at least 0.4 degrees when the box is where it opens: 1 metre wide, 1.2 away.
            foreach (SongEntry entry in Bundled)
            {
                Song song = entry.Load();
                var layout = new SheetLayout(song, song.GuitarPart, SheetView.NotesAndTab);
                float space = Mathf.Min(1f / layout.Width, 0.565f / layout.Height);
                Assert.Greater(2 * Mathf.Atan(space / 2 / 1.2f) * Mathf.Rad2Deg, 0.4f, entry.Title);
            }
        }

        [Test]
        public void OddFilesStillMakePages()
        {
            var song = new Song { Title = new string('W', 300) };
            song.Measures.Add(new Measure { Length = Song.TicksPerQuarter * 4 });
            var part = new Part();
            song.Parts.Add(part);
            Check(song, new SheetLayout(song, part, SheetView.NotesAndTab), "no notes, tempo or clef");

            // Far more notes, staves and words in one bar than a line has room for.
            part.Staves = 6;
            for (int i = 0; i < 400; i++)
            {
                part.Notes.Add(new Note { Start = i * 90, Duration = 90, Pitch = i % 128, Staff = 1 + i % 9, Voice = 1 + i % 5 });
                part.Lyrics.Add(new Lyric { Tick = i * 90, Text = "word", Verse = 1 + i % 2 });
            }
            Check(song, new SheetLayout(song, part, SheetView.NotesAndTab), "crowded");
        }

        static void Check(Song song, SheetLayout layout, string what)
        {
            Assert.AreEqual(song.Measures.Count, layout.Lines.Sum(l => l.Measures), what);
            Assert.Greater(layout.Pages.Count, 0, what);
            foreach (Ink page in layout.Pages)
            {
                Assert.GreaterOrEqual(page.Left, 0, what);
                Assert.LessOrEqual(page.Right, layout.Width, what);
                Assert.LessOrEqual(page.Top, 0, what);
                Assert.GreaterOrEqual(page.Bottom, -layout.Height, what);
                Assert.IsFalse(page.Points.Any(p => float.IsNaN(p.x) || float.IsNaN(p.y)), what);
                Assert.AreEqual(page.Points.Count, page.Edges.Count, what);
                Assert.IsTrue(page.Triangles.All(i => i >= 0 && i < page.Points.Count), what);
            }
            foreach (SheetLayout.Line line in layout.Lines)
            {
                for (int i = 1; i < line.Moments.Count; i++) Assert.Greater(line.Moments[i].x, line.Moments[i - 1].x, what);
                Assert.GreaterOrEqual(line.Bottom, -layout.Height, what);
            }
            for (int i = 1; i < layout.Lines.Count; i++)
                if (layout.Lines[i].Page == layout.Lines[i - 1].Page) Assert.Less(layout.Lines[i].Top, layout.Lines[i - 1].Bottom, what);
        }
    }
}
