using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace GuitarAR.Songs
{
    /// <summary>Guitar Pro stores words as one text per verse. This gives each syllable its note.</summary>
    static class GuitarProLyrics
    {
        public static void Add(Part part, string text, int startTick, int verse)
        {
            if (string.IsNullOrWhiteSpace(text)) return;
            text = Regex.Replace(text, @"\[[^\]]*\]", ""); // Comments in square brackets aren't sung.
            List<int> beats = part.Notes.Where(n => !n.IsGrace && !n.TiedFromPrevious && n.Start >= startTick)
                .Select(n => n.Start).Distinct().OrderBy(t => t).ToList();
            int beat = 0;
            foreach (string word in text.Split(new[] { ' ', '\r', '\n', '\t' }, StringSplitOptions.RemoveEmptyEntries))
            {
                string[] syllables = word.Split('-');
                for (int i = 0; i < syllables.Length; i++, beat++)
                {
                    if (beat >= beats.Count) return;
                    // An empty syllable means that the last one is held. A plus joins two words on one note.
                    if (syllables[i].Length > 0)
                        part.Lyrics.Add(new Lyric { Tick = beats[beat], Text = syllables[i].Replace('+', ' '), Hyphen = i < syllables.Length - 1, Verse = verse });
                }
            }
        }

        /// <summary>
        /// Bars inside an ending are only marked at its start, so carry the mark on to the repeat sign.
        /// </summary>
        public static void SpreadEndings(List<Measure> measures)
        {
            for (int i = 1; i < measures.Count; i++)
            {
                Measure m = measures[i], previous = measures[i - 1];
                if (m.Endings != 0 || previous.Endings == 0 || previous.RepeatPlays > 0 || m.RepeatStart) continue;
                int end = i;
                while (end < measures.Count && measures[end].RepeatPlays == 0 && measures[end].Endings == 0 && !measures[end].RepeatStart) end++;
                if (end < measures.Count && measures[end].Endings == 0 && measures[end].RepeatPlays > 0) m.Endings = previous.Endings;
            }
        }
    }
}
