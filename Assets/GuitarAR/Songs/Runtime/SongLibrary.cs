using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using UnityEngine;

namespace GuitarAR.Songs
{
    public enum SongShelf { Classics, Exercises, MyFiles }

    /// <summary>A song that can be opened. Nothing is read until then.</summary>
    public sealed class SongEntry
    {
        readonly Func<byte[]> _read;

        internal SongEntry(SongShelf shelf, string title, Func<byte[]> read)
        {
            Shelf = shelf;
            Title = title;
            _read = read;
        }

        public SongShelf Shelf { get; }
        /// <summary>The name in the list. A file of the player's own is listed by its file name.</summary>
        public string Title { get; }

        /// <summary>Safe on any thread.</summary>
        /// <exception cref="SongImportException">The file can't be read. The message is for the player.</exception>
        public Song Load()
        {
            byte[] data;
            try { data = _read(); }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
            {
                throw new SongImportException("The app isn't able to open this file.", e);
            }
            return SongImporter.Import(data, Title);
        }
    }

    /// <summary>
    /// The songs that the app has, and the one the player has chosen. Any feature may read
    /// <see cref="Current"/> and listen to <see cref="CurrentChanged"/>. Use it from the main thread.
    /// </summary>
    public static class SongLibrary
    {
        const string ResourcesFolder = "GuitarARSongs/";
        static int _request;

        /// <summary>The chosen song, or null.</summary>
        public static Song Current { get; private set; }
        public static event Action CurrentChanged;

        /// <summary>
        /// Where the player's own files go. On a headset this is
        /// /sdcard/Android/data/com.joesterne.guitararpractice/files/Songs.
        /// </summary>
        public static string MyFilesFolder => Path.Combine(Application.persistentDataPath, "Songs");

        /// <summary>Lists a shelf afresh, so files copied while the app runs show up.</summary>
        public static List<SongEntry> List(SongShelf shelf) =>
            shelf == SongShelf.MyFiles ? ListFolder(MyFilesFolder) : ListBundled(shelf);

        static List<SongEntry> ListBundled(SongShelf shelf)
        {
            var result = new List<SongEntry>();
            foreach (TextAsset asset in Resources.LoadAll<TextAsset>(ResourcesFolder + shelf).OrderBy(a => a.name, StringComparer.Ordinal))
            {
                byte[] data = asset.bytes;
                // File names start with a number, which puts easy songs first.
                result.Add(new SongEntry(shelf, asset.name.Substring(asset.name.IndexOf(' ') + 1), () => data));
            }
            return result;
        }

        internal static List<SongEntry> ListFolder(string folder)
        {
            Directory.CreateDirectory(folder);
            return Directory.EnumerateFiles(folder, "*", SearchOption.AllDirectories)
                .Where(path => SongImporter.Extensions.Contains(Path.GetExtension(path).ToLowerInvariant()))
                .OrderBy(Path.GetFileNameWithoutExtension, StringComparer.CurrentCultureIgnoreCase)
                .Select(path => new SongEntry(SongShelf.MyFiles, Path.GetFileNameWithoutExtension(path), () => ReadFile(path)))
                .ToList();
        }

        static byte[] ReadFile(string path)
        {
            if (new FileInfo(path).Length > SongImporter.MaxBytes) throw new SongImportException("This file is too large to be a song.");
            return File.ReadAllBytes(path);
        }

        /// <summary>
        /// Opens a song in the background and makes it <see cref="Current"/>. If the player picks another
        /// before it is ready, the later choice wins. The current song stays if this one can't be read.
        /// </summary>
        /// <exception cref="SongImportException">The file can't be read. The message is for the player.</exception>
        public static async Task<Song> Choose(SongEntry entry)
        {
            int request = ++_request;
            Song song = await Task.Run(entry.Load);
            if (request == _request) SetCurrent(song);
            return song;
        }

        public static void SetCurrent(Song song)
        {
            _request++;
            Current = song;
            CurrentChanged?.Invoke();
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void Reset()
        {
            _request = 0;
            Current = null;
            CurrentChanged = null;
        }
    }
}
