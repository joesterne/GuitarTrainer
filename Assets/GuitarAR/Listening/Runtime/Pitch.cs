using System;

namespace GuitarAR.Listening
{
    /// <summary>Conversions between frequency and MIDI note numbers. Fractions of a number are cents: 40.25 is E2 plus 25 cents.</summary>
    public static class Pitch
    {
        static readonly string[] Names = { "C", "C#", "D", "D#", "E", "F", "F#", "G", "G#", "A", "A#", "B" };

        /// <summary>Open strings in standard tuning. Index 0 is string 1, the thinnest.</summary>
        public static readonly int[] StandardTuning = { 64, 59, 55, 50, 45, 40 };

        public static float ToMidi(double frequency, double concertA = 440.0) =>
            (float)(69.0 + 12.0 * Math.Log(frequency / concertA, 2.0));

        public static double ToFrequency(double midi, double concertA = 440.0) =>
            concertA * Math.Pow(2.0, (midi - 69.0) / 12.0);

        public static int Nearest(float midi) => (int)Math.Floor(midi + 0.5f);

        /// <summary>For example "E2" for the lowest open string.</summary>
        public static string Name(int midi) => Names[((midi % 12) + 12) % 12] + ((int)Math.Floor(midi / 12.0) - 1);
    }
}
