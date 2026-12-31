using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using UnityEngine;

namespace GuitarAR.Takes
{
    /// <summary>
    /// The takes saved on this device. Each is a folder with take.json, sound.wav, which any audio program
    /// can open, and hands.bin. Only <see cref="Folder"/> needs the main thread, the first time.
    /// </summary>
    public static class TakeLibrary
    {
        const string InfoFile = "take.json", SoundFile = "sound.wav", HandsFile = "hands.bin", Unfinished = ".saving-";

        // Tells the saves of this run from ones that an earlier run left behind.
        static readonly string OwnUnfinished = Unfinished + Guid.NewGuid().ToString("N").Substring(0, 8) + "-";
        static string _folder;

        public static string Folder
        {
            get => _folder ??= Path.Combine(Application.persistentDataPath, "Takes");
            internal set => _folder = value;
        }

        /// <summary>Newest first. Folders that can't be read are left out, and left alone.</summary>
        public static List<TakeInfo> List()
        {
            var takes = new List<TakeInfo>();
            if (!Directory.Exists(Folder)) return takes;
            foreach (string folder in Directory.GetDirectories(Folder))
            {
                string name = Path.GetFileName(folder);
                if (name.StartsWith(OwnUnfinished, StringComparison.Ordinal)) continue;    // Being saved right now.
                if (name.StartsWith(Unfinished, StringComparison.Ordinal))
                {
                    Directory.Delete(folder, true);        // The app was closed while saving.
                    continue;
                }
                string file = Path.Combine(folder, InfoFile);
                if (!File.Exists(file)) continue;
                try
                {
                    var info = JsonUtility.FromJson<TakeInfo>(File.ReadAllText(file));
                    info.Folder = folder;
                    takes.Add(info);
                }
                catch (Exception e) { Debug.LogWarning($"The take in {folder} can't be read: {e.Message}"); }
            }
            return takes.OrderByDescending(t => t.RecordedAt).ToList();
        }

        /// <summary>Saves a new take. It appears in the list only once all of it has been written.</summary>
        public static void Save(Take take)
        {
            string unfinished = Path.Combine(Folder, OwnUnfinished + take.Info.id);
            Directory.CreateDirectory(unfinished);
            try
            {
                using (var file = new BinaryWriter(File.Create(Path.Combine(unfinished, SoundFile)))) WriteWav(file, take.Samples, take.SampleRate);
                using (var file = new BinaryWriter(new BufferedStream(File.Create(Path.Combine(unfinished, HandsFile)), 1 << 16))) take.Hands.Write(file);
                File.WriteAllText(Path.Combine(unfinished, InfoFile), JsonUtility.ToJson(take.Info, true));

                string name = Path.Combine(Folder, take.Info.RecordedAt.ToString("yyyy-MM-dd_HH-mm-ss")), folder = name;
                for (int i = 2; Directory.Exists(folder); i++) folder = $"{name}-{i}";
                Directory.Move(unfinished, folder);
                take.Info.Folder = folder;
            }
            catch
            {
                // Most likely the storage is full, so don't keep half a take on it.
                try { Directory.Delete(unfinished, true); }
                catch (IOException) { }
                throw;
            }
        }

        /// <summary>Saves changed details of a take that is already in the library.</summary>
        public static void SaveInfo(TakeInfo info) => File.WriteAllText(Path.Combine(info.Folder, InfoFile), JsonUtility.ToJson(info, true));

        /// <summary>Throws an IOException or InvalidDataException if the files are damaged or gone.</summary>
        public static Take Load(TakeInfo info)
        {
            short[] samples;
            int rate;
            using (var file = new BinaryReader(File.OpenRead(Path.Combine(info.Folder, SoundFile)))) samples = ReadWav(file, out rate);
            using var hands = new BinaryReader(new BufferedStream(File.OpenRead(Path.Combine(info.Folder, HandsFile)), 1 << 16));
            return new Take(info, samples, rate, HandTrack.Read(hands));
        }

        /// <summary>Removes a take for good.</summary>
        public static void Delete(TakeInfo info)
        {
            Directory.Delete(info.Folder, true);
            info.Folder = null;
        }

        static void WriteWav(BinaryWriter file, short[] samples, int rate)
        {
            var bytes = new byte[samples.Length * 2];
            Buffer.BlockCopy(samples, 0, bytes, 0, bytes.Length);
            file.Write(Encoding.ASCII.GetBytes("RIFF"));
            file.Write(36 + bytes.Length);
            file.Write(Encoding.ASCII.GetBytes("WAVEfmt "));
            file.Write(16);
            file.Write((short)1);
            file.Write((short)1);
            file.Write(rate);
            file.Write(rate * 2);
            file.Write((short)2);
            file.Write((short)16);
            file.Write(Encoding.ASCII.GetBytes("data"));
            file.Write(bytes.Length);
            file.Write(bytes);
        }

        static short[] ReadWav(BinaryReader file, out int rate)
        {
            string Name() => Encoding.ASCII.GetString(file.ReadBytes(4));
            rate = 0;
            if (Name() != "RIFF") throw new InvalidDataException("The sound isn't a WAV file.");
            file.ReadInt32();
            if (Name() != "WAVE") throw new InvalidDataException("The sound isn't a WAV file.");
            while (true)
            {
                string part = Name();
                if (part.Length < 4) throw new EndOfStreamException("The sound file is cut short.");
                int length = file.ReadInt32();
                if (part == "fmt ")
                {
                    short format = file.ReadInt16(), channels = file.ReadInt16();
                    rate = file.ReadInt32();
                    file.ReadBytes(6);
                    if (format != 1 || channels != 1 || file.ReadInt16() != 16 || rate <= 0) throw new InvalidDataException("Only 16-bit mono sound is supported.");
                    file.ReadBytes(length - 16);
                }
                else if (part == "data")
                {
                    byte[] bytes = file.ReadBytes(length);
                    if (rate == 0 || bytes.Length != length) throw new EndOfStreamException("The sound file is cut short.");
                    var samples = new short[length / 2];
                    Buffer.BlockCopy(bytes, 0, samples, 0, samples.Length * 2);
                    return samples;
                }
                else file.ReadBytes(length + (length & 1));
            }
        }
    }
}
