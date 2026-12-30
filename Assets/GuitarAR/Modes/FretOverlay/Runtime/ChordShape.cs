using System.Collections.Generic;

namespace GuitarAR.Modes.FretOverlay
{
    /// <summary>
    /// A chord as guitarists write it: one character per string from the thickest to the thinnest, with
    /// x for a string that isn't played. Fingers are 1 for index to 4 for little.
    /// </summary>
    public sealed class ChordShape
    {
        public readonly string Name;
        public readonly IReadOnlyList<FretNote> Notes;

        ChordShape(string name, string frets, string fingers)
        {
            Name = name;
            var notes = new List<FretNote>();
            for (int i = 0; i < 6; i++)
            {
                int stringNumber = 6 - i;
                if (frets[i] == 'x') notes.Add(FretNote.Mute(stringNumber));
                else notes.Add(new FretNote(stringNumber, frets[i] - '0', fingers[i] == '-' ? (Finger?)null : (Finger)(fingers[i] - '0')));
            }
            Notes = notes;
        }

        /// <summary>First chords, roughly in the order that beginners meet them.</summary>
        public static readonly IReadOnlyList<ChordShape> Beginner = new[]
        {
            new ChordShape("E minor", "022000", "-23---"),
            new ChordShape("G major", "320003", "21---3"),
            new ChordShape("C major", "x32010", "-32-1-"),
            new ChordShape("D major", "xx0232", "---132"),
            new ChordShape("A minor", "x02210", "--231-"),
            new ChordShape("E major", "022100", "-231--"),
            new ChordShape("A major", "x02220", "--123-"),
            new ChordShape("D minor", "xx0231", "---231"),
            new ChordShape("B7", "x21202", "-213-4"),
            new ChordShape("F major", "133211", "134211")
        };
    }
}
