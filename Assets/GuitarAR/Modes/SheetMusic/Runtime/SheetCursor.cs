using System.Linq;
using UnityEngine;

namespace GuitarAR.Modes.SheetMusic
{
    /// <summary>Finds where on the page a moment in the music is.</summary>
    static class SheetCursor
    {
        /// <param name="tick">The written position, which must lie in that bar.</param>
        public static (SheetLayout.Line line, float x) Find(SheetLayout layout, int measure, int tick, int songLength)
        {
            int at = layout.Lines.FindLastIndex(l => l.FirstMeasure <= measure);
            SheetLayout.Line line = layout.Lines[Mathf.Max(0, at)];
            var moments = line.Moments;
            int i = moments.FindLastIndex(m => m.tick <= tick);
            if (i < 0) return (line, moments[0].x);
            var (from, x) = moments[i];
            if (i + 1 < moments.Count) return (line, Mathf.Lerp(x, moments[i + 1].x, Mathf.InverseLerp(from, moments[i + 1].tick, tick)));
            // After the last note there is only the end of the line.
            int end = at + 1 < layout.Lines.Count ? layout.Lines[at + 1].Moments.First().tick : songLength;
            return (line, Mathf.Lerp(x, Mathf.Min(x + 7, layout.Width - 2.2f), Mathf.InverseLerp(from, end, tick)));
        }
    }
}
