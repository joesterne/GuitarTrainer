using System;
using System.Collections.Generic;
using System.Linq;

namespace GuitarAR.Songs
{
    /// <summary>
    /// Chooses strings and frets for notes that have none. It prefers low positions, small stretches
    /// and little movement along the neck. Positions that the file gives are never changed.
    /// </summary>
    public static class FretFinder
    {
        /// <summary>E4 B3 G3 D3 A2 E2, from the thinnest string.</summary>
        public static readonly IReadOnlyList<int> StandardTuning = new[] { 64, 59, 55, 50, 45, 40 };
        public static readonly IReadOnlyList<int> StandardBass = new[] { 43, 38, 33, 28 };

        const int LastFret = 20, MaxStretch = 4, MaxShapes = 24;

        sealed class Shape
        {
            public (int line, int fret)[] Positions;
            /// <summary>Fret of the index finger. Negative if every string is open, so the hand can be anywhere.</summary>
            public int Hand = -1;
            public double Effort, Total;
            public Shape Previous;
        }

        /// <returns>True if at least one position was chosen.</returns>
        public static bool FillIn(Part part)
        {
            if (!part.IsFretted || part.Notes.All(n => n.String > 0)) return false;

            var steps = new List<(List<Note> notes, List<Shape> shapes)>();
            foreach (var group in part.Notes.GroupBy(n => (n.Start, n.IsGrace)))
            {
                List<Note> notes = group.ToList();
                List<Shape> shapes = Shapes(part, notes);
                if (shapes.Count > 0) steps.Add((notes, shapes));
            }
            if (steps.Count == 0) return false;

            // Shortest path: for every shape, the least total effort of any way to get there.
            for (int i = 0; i < steps.Count; i++)
            {
                foreach (Shape shape in steps[i].shapes)
                {
                    shape.Total = shape.Effort;
                    if (i == 0) continue;
                    shape.Previous = steps[i - 1].shapes.OrderBy(p => p.Total + Move(p, shape)).First();
                    shape.Total += shape.Previous.Total + Move(shape.Previous, shape);
                    if (shape.Hand < 0) shape.Hand = shape.Previous.Hand;
                }
            }

            bool guessed = false;
            Shape best = steps[steps.Count - 1].shapes.OrderBy(s => s.Total).First();
            for (int i = steps.Count - 1; i >= 0; i--, best = best.Previous)
            {
                for (int n = 0; n < best.Positions.Length; n++)
                {
                    Note note = steps[i].notes[n];
                    if (note.String > 0) continue;
                    (note.String, note.Fret) = best.Positions[n];
                    note.PositionIsGuess = guessed = true;
                }
            }
            return guessed;
        }

        static double Move(Shape from, Shape to) => from.Hand < 0 || to.Hand < 0 ? 0 : Math.Abs(from.Hand - to.Hand);

        /// <summary>Ways to hold a group of notes. Removes notes from the list that can't be held together.</summary>
        static List<Shape> Shapes(Part part, List<Note> notes)
        {
            notes.RemoveAll(n => n.String == 0 && Options(part, n).Count == 0);
            // More notes than strings: keep the outer ones, which carry the melody and the bass.
            while (notes.Count > part.Tuning.Count) notes.RemoveAt(notes.Count / 2);
            while (notes.Count > 0)
            {
                var found = new List<Shape>();
                Search(notes.Select(n => Options(part, n)).ToList(), new (int, int)[notes.Count], 0, found);
                if (found.Count > 0) return found.OrderBy(s => s.Effort).Take(MaxShapes).ToList();
                // Never drop a note that has a position. If only those are left, take them as they are.
                int drop = notes.FindIndex(notes.Count / 2, n => n.String == 0);
                if (drop < 0) drop = notes.FindIndex(n => n.String == 0);
                if (drop < 0) return new List<Shape> { Measure(notes.Select(n => (n.String, n.Fret)).ToArray()) };
                notes.RemoveAt(drop);
            }
            return new List<Shape>();
        }

        static List<(int, int)> Options(Part part, Note note)
        {
            var result = new List<(int, int)>();
            if (note.String > 0)
            {
                result.Add((note.String, note.Fret));
                return result;
            }
            for (int s = 0; s < part.Tuning.Count; s++)
            {
                int fret = note.Pitch - part.Tuning[s] - part.Capo;
                if (fret >= 0 && fret <= LastFret - part.Capo) result.Add((s + 1, fret));
            }
            return result;
        }

        static void Search(List<List<(int line, int fret)>> options, (int line, int fret)[] chosen, int depth, List<Shape> found)
        {
            if (depth == options.Count)
            {
                Shape shape = Measure(((int, int)[])chosen.Clone());
                found.Add(shape);
                return;
            }
            foreach (var option in options[depth])
            {
                bool fits = true;
                for (int i = 0; i < depth && fits; i++)
                    fits = chosen[i].line != option.line &&
                           (option.fret == 0 || chosen[i].fret == 0 || Math.Abs(option.fret - chosen[i].fret) <= MaxStretch);
                if (!fits) continue;
                chosen[depth] = option;
                Search(options, chosen, depth + 1, found);
            }
        }

        static Shape Measure((int line, int fret)[] positions)
        {
            var shape = new Shape { Positions = positions };
            int low = int.MaxValue, high = 0;
            foreach (var (_, fret) in positions)
            {
                if (fret == 0) continue;
                low = Math.Min(low, fret);
                high = Math.Max(high, fret);
            }
            if (high == 0) return shape;
            // A single note can be reached with any finger, so the hand prefers to stay in first position.
            shape.Hand = high - low == 0 && low <= 4 ? 1 : low;
            shape.Effort = low * 0.3 + (high - low) * 0.5;
            return shape;
        }
    }
}
