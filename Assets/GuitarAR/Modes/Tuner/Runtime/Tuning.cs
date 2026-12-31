using System.Collections.Generic;
using System.Linq;
using GuitarAR.Listening;

namespace GuitarAR.Modes.Tuner
{
    /// <summary>The notes that the six open strings should sound.</summary>
    public sealed class Tuning
    {
        public readonly string Name;
        readonly int[] _midi;

        /// <param name="midi">From the thickest string to the thinnest, as guitarists write a tuning.</param>
        Tuning(string name, params int[] midi)
        {
            Name = name;
            _midi = midi.Reverse().ToArray();
        }

        public static readonly IReadOnlyList<Tuning> All = new[]
        {
            new Tuning("Standard", 40, 45, 50, 55, 59, 64),
            new Tuning("Drop D", 38, 45, 50, 55, 59, 64),
            new Tuning("Half step down", 39, 44, 49, 54, 58, 63),
            new Tuning("Whole step down", 38, 43, 48, 53, 57, 62),
            new Tuning("Open G", 38, 43, 50, 55, 59, 62),
            new Tuning("DADGAD", 38, 45, 50, 55, 57, 62)
        };

        public int Strings => _midi.Length;

        /// <param name="stringNumber">1 is the thinnest.</param>
        public int Midi(int stringNumber) => _midi[stringNumber - 1];

        /// <summary>The note's letter without its octave, such as "F#".</summary>
        public string Letter(int stringNumber) => Pitch.Name(Midi(stringNumber)).TrimEnd('0', '1', '2', '3', '4', '5', '6', '7', '8', '9');

        public int NearestString(float pitch) =>
            Enumerable.Range(1, Strings).OrderBy(s => System.Math.Abs(pitch - Midi(s))).First();
    }
}
