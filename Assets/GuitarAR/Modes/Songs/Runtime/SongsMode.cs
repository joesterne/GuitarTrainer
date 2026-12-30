using System;
using System.Collections.Generic;
using System.Linq;
using GuitarAR.Songs;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace GuitarAR.Modes.Songs
{
    /// <summary>
    /// The list of songs. Choosing one makes it <see cref="SongLibrary.Current"/>, which the sheet music,
    /// practice tools and backing band read. This mode doesn't show or play the music itself.
    /// </summary>
    public sealed class SongsMode : PracticeMode
    {
        [SerializeField, Tooltip("In the order of SongShelf.")] Button[] shelves;
        [SerializeField] Button[] rows;
        [SerializeField] Button previous, next;
        [SerializeField] TMP_Text page, details;

        static readonly Color Off = new Color(0.20f, 0.22f, 0.28f), On = new Color(0.16f, 0.50f, 0.38f);

        List<SongEntry> _entries = new List<SongEntry>();
        SongShelf _shelf;
        SongEntry _chosen;
        int _page;

        int Pages => Mathf.Max(1, Mathf.CeilToInt(_entries.Count / (float)rows.Length));

        protected override void OnEnter()
        {
            Vector3 facing = Vector3.ProjectOnPlane(Context.Head.forward, Vector3.up);
            if (facing.sqrMagnitude < 0.04f) facing = Vector3.ProjectOnPlane(Context.Head.up, Vector3.up);
            Quaternion rotation = Quaternion.LookRotation(facing);
            // Near enough to touch, and low enough to see the room over it.
            transform.position = Context.Head.position + rotation * new Vector3(0.05f, -0.16f, 0.55f);
            transform.rotation = Quaternion.LookRotation(transform.position - Context.Head.position);

            for (int i = 0; i < shelves.Length; i++)
            {
                var shelf = (SongShelf)i;
                shelves[i].onClick.AddListener(() => Open(shelf));
            }
            for (int i = 0; i < rows.Length; i++)
            {
                int row = i;
                rows[i].onClick.AddListener(() => Choose(_page * rows.Length + row));
            }
            previous.onClick.AddListener(() => Turn(-1));
            next.onClick.AddListener(() => Turn(1));

            Open(SongShelf.Classics);
            details.text = SongLibrary.Current == null ? "Choose a song" : Describe(SongLibrary.Current);
        }

        void Open(SongShelf shelf)
        {
            _shelf = shelf;
            _page = 0;
            _entries = new List<SongEntry>();
            try { _entries = SongLibrary.List(shelf); }
            catch (Exception e)
            {
                Debug.LogException(e, this);
                details.text = "The app isn't able to open the folder for your files.";
                Refresh();
                return;
            }
            if (shelf == SongShelf.MyFiles && _entries.Count == 0)
                details.text = "No files yet\n<size=70%>Connect the headset to a computer and copy MusicXML, MIDI or Guitar Pro files to this folder, then press My files again:\n\n" +
                               SongLibrary.MyFilesFolder + "</size>";
            Refresh();
        }

        void Turn(int by)
        {
            _page = Mathf.Clamp(_page + by, 0, Pages - 1);
            Refresh();
        }

        async void Choose(int index)
        {
            if (index >= _entries.Count) return;
            SongEntry entry = _chosen = _entries[index];
            details.text = "Opening " + Plain(entry.Title);
            Refresh();
            string result;
            try { result = Describe(await SongLibrary.Choose(entry)); }
            catch (SongImportException e)
            {
                Debug.LogWarning($"Could not open {entry.Title}: {e}");
                result = $"{Plain(entry.Title)}\n<size=70%>{e.Message}</size>";
            }
            // The mode may have been closed, or another song chosen, in the meantime.
            if (this != null && _chosen == entry) details.text = result;
        }

        void Refresh()
        {
            for (int i = 0; i < shelves.Length; i++) shelves[i].image.color = i == (int)_shelf ? On : Off;
            for (int i = 0; i < rows.Length; i++)
            {
                int index = _page * rows.Length + i;
                bool used = index < _entries.Count;
                rows[i].gameObject.SetActive(used);
                if (!used) continue;
                rows[i].GetComponentInChildren<TMP_Text>().text = Plain(_entries[index].Title);
                rows[i].image.color = _entries[index] == _chosen ? On : Off;
            }
            previous.interactable = _page > 0;
            next.interactable = _page < Pages - 1;
            page.text = $"{_page + 1} of {Pages}";
        }

        static string Describe(Song song)
        {
            var time = TimeSpan.FromSeconds(new PlayedSong(song).Duration);
            string by = song.Composer.Length > 0 ? song.Composer : song.Artist;
            string parts = string.Join("\n", song.Parts.Take(6).Select(p => (p == song.GuitarPart ? "<b>" + Plain(p.Name) + "</b>" : Plain(p.Name))));
            if (song.Parts.Count > 6) parts += $"\nand {song.Parts.Count - 6} more";
            return $"{Plain(song.Title)}\n<size=70%>{Plain(by)}\n\n{(int)time.TotalMinutes}:{time.Seconds:00}, {song.Measures.Count} bars, " +
                   $"{song.Tempos[0].QuartersPerMinute:0} beats a minute\n\n{parts}" +
                   string.Concat(song.Warnings.Select(w => "\n\n" + w)) + "</size>";
        }

        /// <summary>Names come from files, so they must not be taken for formatting.</summary>
        static string Plain(string text) => text.Replace("<", "<\u200B");
    }
}
