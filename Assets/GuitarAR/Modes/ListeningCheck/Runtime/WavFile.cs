using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEngine;

namespace GuitarAR.Modes.ListeningCheck
{
    /// <summary>Writes mono 16-bit sound, which any audio program can open.</summary>
    static class WavFile
    {
        public static void Write(string path, IReadOnlyList<float> samples, int rate)
        {
            using var writer = new BinaryWriter(File.Create(path));
            int bytes = samples.Count * 2;
            writer.Write(Encoding.ASCII.GetBytes("RIFF"));
            writer.Write(36 + bytes);
            writer.Write(Encoding.ASCII.GetBytes("WAVEfmt "));
            writer.Write(16);
            writer.Write((short)1);
            writer.Write((short)1);
            writer.Write(rate);
            writer.Write(rate * 2);
            writer.Write((short)2);
            writer.Write((short)16);
            writer.Write(Encoding.ASCII.GetBytes("data"));
            writer.Write(bytes);
            foreach (float sample in samples) writer.Write((short)(Mathf.Clamp(sample, -1f, 1f) * short.MaxValue));
        }
    }
}
