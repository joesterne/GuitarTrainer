using System;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Xml;
using System.Xml.Linq;

namespace GuitarAR.Songs
{
    /// <summary>A song file that can't be read. The message is written for the player.</summary>
    public sealed class SongImportException : Exception
    {
        public SongImportException(string message, Exception inner = null) : base(message, inner) { }
    }

    /// <summary>
    /// Reads MusicXML, MIDI and Guitar Pro 3 to 8 files. Goes by what is in the file, not its name.
    /// Uses nothing from Unity, so it can run on any thread.
    /// </summary>
    public static class SongImporter
    {
        public static readonly string[] Extensions =
            { ".musicxml", ".mxl", ".xml", ".mid", ".midi", ".gp", ".gpx", ".gp5", ".gp4", ".gp3" };

        /// <summary>Far above any real song. Protects the headset's memory from damaged files.</summary>
        internal const int MaxBytes = 64 * 1024 * 1024;

        /// <param name="data">The whole file.</param>
        /// <param name="fallbackTitle">Used if the file doesn't name the song, usually its file name.</param>
        /// <exception cref="SongImportException">The file can't be read.</exception>
        public static Song Import(byte[] data, string fallbackTitle)
        {
            try
            {
                if (data.Length > MaxBytes) throw new SongImportException("This file is too large to be a song.");
                Song song = Read(data);
                Finish(song, fallbackTitle);
                return song;
            }
            catch (SongImportException) { throw; }
            catch (Exception e)
            {
                // The file comes from outside, so anything can be wrong with it.
                throw new SongImportException("This file seems to be damaged and can't be read.", e);
            }
        }

        static Song Read(byte[] data)
        {
            if (StartsWith(data, "MThd") || StartsWith(data, "RIFF")) return new MidiImporter(data).Read();
            if (StartsWith(data, "BCFZ") || StartsWith(data, "BCFS"))
                return new GuitarProXmlImporter(ParseXml(GpxContainer.ReadFile(data, "score.gpif"))).Read();
            if (data.Length > 20 && Encoding.ASCII.GetString(data, 1, 18) == "FICHIER GUITAR PRO")
                return new GuitarProBinaryImporter(data).Read();
            if (StartsWith(data, "PK")) return ReadZip(data);

            XElement root = null;
            try { root = ParseXml(data); }
            catch (XmlException) { }
            return root == null ? throw NotASong() : ReadXml(root);
        }

        static Song ReadXml(XElement root)
        {
            switch (root.Name.LocalName)
            {
                case "score-partwise":
                case "score-timewise": return new MusicXmlImporter(root).Read();
                case "GPIF": return new GuitarProXmlImporter(root).Read();
                default: throw NotASong();
            }
        }

        static Song ReadZip(byte[] data)
        {
            using var zip = new ZipArchive(new MemoryStream(data), ZipArchiveMode.Read);
            ZipArchiveEntry score = zip.Entries.FirstOrDefault(e => e.Name == "score.gpif");
            if (score == null)
            {
                // Compressed MusicXML names its main file in a small index.
                ZipArchiveEntry index = zip.GetEntry("META-INF/container.xml");
                string path = index == null ? null
                    : ParseXml(Unzip(index)).Descendants().FirstOrDefault(e => e.Name.LocalName == "rootfile")?.Attribute("full-path")?.Value;
                score = path == null ? null : zip.GetEntry(path);
                score ??= zip.Entries.FirstOrDefault(e => !e.FullName.StartsWith("META-INF", StringComparison.Ordinal) &&
                    (e.Name.EndsWith(".xml", StringComparison.OrdinalIgnoreCase) || e.Name.EndsWith(".musicxml", StringComparison.OrdinalIgnoreCase)));
            }
            return score == null ? throw NotASong() : ReadXml(ParseXml(Unzip(score)));
        }

        static byte[] Unzip(ZipArchiveEntry entry)
        {
            using Stream stream = entry.Open();
            using var result = new MemoryStream();
            var buffer = new byte[65536];
            int read;
            while ((read = stream.Read(buffer, 0, buffer.Length)) > 0)
            {
                if (result.Length + read > MaxBytes) throw new SongImportException("This file is too large to be a song.");
                result.Write(buffer, 0, read);
            }
            return result.ToArray();
        }

        static XElement ParseXml(byte[] data)
        {
            // MusicXML files name a DTD on the internet. It must be neither fetched nor expanded.
            var settings = new XmlReaderSettings { DtdProcessing = DtdProcessing.Ignore, XmlResolver = null };
            using var reader = XmlReader.Create(new MemoryStream(data), settings);
            return XElement.Load(reader);
        }

        static bool StartsWith(byte[] data, string text)
        {
            if (data.Length < text.Length) return false;
            for (int i = 0; i < text.Length; i++)
                if (data[i] != text[i]) return false;
            return true;
        }

        static SongImportException NotASong() =>
            new SongImportException("This isn't a MusicXML, MIDI or Guitar Pro file that the app can read.");

        /// <summary>What every format needs at the end, so that readers of the song can rely on it.</summary>
        static void Finish(Song song, string fallbackTitle)
        {
            if (string.IsNullOrWhiteSpace(song.Title)) song.Title = fallbackTitle ?? "";
            song.Title = song.Title.Trim();
            if (song.Measures.Count == 0 || song.Parts.All(p => p.Notes.Count == 0))
                throw new SongImportException("There are no notes in this file.");

            // Later changes at the same tick win.
            var tempos = song.Tempos.Where(t => t.QuartersPerMinute >= 5 && t.QuartersPerMinute <= 1000)
                .GroupBy(t => Math.Max(0, t.Tick)).OrderBy(g => g.Key).Select(g => new TempoChange(g.Key, g.Last().QuartersPerMinute)).ToList();
            if (tempos.Count == 0 || tempos[0].Tick > 0) tempos.Insert(0, new TempoChange(0, 120));
            song.Tempos.Clear();
            song.Tempos.AddRange(tempos);

            for (int i = 0; i < song.Parts.Count; i++)
            {
                Part part = song.Parts[i];
                if (string.IsNullOrWhiteSpace(part.Name)) part.Name = part.IsPercussion ? "Drums" : "Part " + (i + 1);
                part.Name = part.Name.Trim();
                part.Program = Math.Max(0, Math.Min(127, part.Program));
                foreach (Note note in part.Notes) note.Velocity = Math.Max(1, Math.Min(127, note.Velocity));
                // LINQ sorting keeps the file's order for equal notes, which grace notes depend on.
                var sorted = part.Notes.Where(n => n.Pitch >= 0 && n.Pitch <= 127)
                    .OrderBy(n => n.Start).ThenBy(n => n.IsGrace ? 0 : 1).ThenBy(n => n.IsGrace ? 0 : n.Pitch).ToList();
                part.Notes.Clear();
                part.Notes.AddRange(sorted);
            }

            // Music for another instrument can still be played on a guitar, so give it a neck if nothing has one.
            Part guitar = song.GuitarPart;
            if (guitar != null && !song.Parts.Any(p => p.IsFretted)) guitar.Tuning.AddRange(FretFinder.StandardTuning);

            bool guessed = false;
            foreach (Part part in song.Parts) guessed |= FretFinder.FillIn(part);
            if (guessed) song.Warnings.Add("The file doesn't say where every note is played, so the app chose strings and frets.");
        }
    }
}
