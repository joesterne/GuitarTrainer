using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using GuitarAR.Listening;
using GuitarAR.Practice;
using GuitarAR.Songs;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace GuitarAR.Modes.SheetMusic
{
    /// <summary>
    /// Shows the chosen song as sheet music in a box that the player can take hold of and leave anywhere
    /// in the room. Up close it can be held anywhere, and from afar by the bar at the bottom.
    /// </summary>
    public sealed class SheetMusicMode : PracticeMode
    {
        [SerializeField] SheetGrab box;
        [SerializeField] SheetPageView page;
        [SerializeField, Tooltip("Hand and ray grabbing, switched off while the box is locked.")] GameObject[] grabbing;
        [SerializeField] Button previous, next, view, part, smaller, bigger, locked;
        [SerializeField] TMP_Text pageNumber, message;
        [SerializeField] Vector2 paperSize = new Vector2(0.99f, 0.56f);

        const string SizeKey = "SheetMusic.Size", ViewKey = "SheetMusic.View";
        static readonly Color Off = new Color(0.20f, 0.22f, 0.28f), On = new Color(0.16f, 0.50f, 0.38f);

        Song _song;
        Part _part;
        SheetView _view;
        SheetLayout _layout;
        Func<string, float> _ruler;
        int _page, _request;
        float _savedSize;
        SheetLayout.Line _followed;

        internal SheetLayout Layout => _layout;
        internal int Page => _page;
        internal SheetGrab Box => box;

        protected override void OnEnter()
        {
            box.Head = Context.Head;
            box.Size = _savedSize = PlayerPrefs.GetFloat(SizeKey, 1);
            _view = (SheetView)Mathf.Clamp(PlayerPrefs.GetInt(ViewKey, 0), 0, 2);
            _ruler = page.MakeRuler();
            Place();

            previous.onClick.AddListener(() => Turn(-1));
            next.onClick.AddListener(() => Turn(1));
            view.onClick.AddListener(() =>
            {
                _view = (SheetView)(((int)_view + 1) % 3);
                PlayerPrefs.SetInt(ViewKey, (int)_view);
                Redraw(true);
            });
            part.onClick.AddListener(() =>
            {
                List<Part> parts = Playable(_song);
                _part = parts[(parts.IndexOf(_part) + 1) % parts.Count];
                Redraw(true);
            });
            smaller.onClick.AddListener(() => box.Size /= 1.15f);
            bigger.onClick.AddListener(() => box.Size *= 1.15f);
            locked.onClick.AddListener(() => Lock(!box.IsLocked));
            Lock(false);

            SongLibrary.CurrentChanged += Open;
            Open();
        }

        protected override void OnExit()
        {
            SongLibrary.CurrentChanged -= Open;
            _request++;
            if (!Mathf.Approximately(box.Size, _savedSize)) PlayerPrefs.SetFloat(SizeKey, box.Size);
        }

        // The library outlives the scene, which can close without the mode being left first.
        void OnDestroy() => SongLibrary.CurrentChanged -= Open;

        /// <summary>Straight ahead, a little below eye level, like music on a stand.</summary>
        void Place()
        {
            Transform head = Context.Head;
            Vector3 facing = Vector3.ProjectOnPlane(head.forward, Vector3.up);
            if (facing.sqrMagnitude < 0.04f) facing = Vector3.ProjectOnPlane(head.up, Vector3.up);
            box.transform.position = head.position + Quaternion.LookRotation(facing) * new Vector3(0, -0.06f, 1.2f);
            box.transform.rotation = SheetGrab.Facing(box.transform.position, head.position);
        }

        void Lock(bool on)
        {
            box.IsLocked = on;
            foreach (GameObject thing in grabbing) thing.SetActive(!on);
            locked.image.color = on ? On : Off;
            locked.GetComponentInChildren<TMP_Text>().text = on ? "Locked" : "Lock";
        }

        static List<Part> Playable(Song song) => song.Parts.Where(p => p.Notes.Count > 0).ToList();

        void Open()
        {
            _song = SongLibrary.Current;
            _part = _song?.GuitarPart ?? (_song == null ? null : Playable(_song).FirstOrDefault());
            _page = 0;
            Redraw(false);
        }

        async void Redraw(bool keepPlace)
        {
            int request = ++_request;
            Song song = _song;
            Part chosen = _part;
            if (chosen == null)
            {
                _layout = null;
                message.text = song == null ? "Open <b>Songs</b> in the menu and choose one.\nIts music appears here." : "This song has no notes to show.";
                Refresh();
                return;
            }

            // Stay at the bar that is on show now, because pages differ between views.
            int bar = keepPlace && _layout != null ? _layout.Lines.First(l => l.Page == _page).FirstMeasure : 0;
            SheetView wanted = _view;
            Func<string, float> ruler = _ruler;
            SheetLayout made;
            try { made = await Task.Run(() => new SheetLayout(song, chosen, wanted, ruler)); }
            catch (Exception e)
            {
                // The song may have come from any file, so one that can't be drawn must not end the mode.
                if (this == null || request != _request) return;
                Debug.LogWarning($"Could not draw {song.Title}: {e}");
                _layout = null;
                message.text = "The app isn't able to draw this part.\nTry another part or song.";
                Refresh();
                return;
            }
            // The mode may have been closed, or another song chosen, in the meantime.
            if (this == null || request != _request) return;
            _layout = made;
            _page = made.Lines.Last(l => l.FirstMeasure <= bar).Page;
            Refresh();
        }

        /// <summary>Shows where the practice tools are in the song, and turns the page for the player.</summary>
        void Update()
        {
            SongTransport playing = SongTransport.Current;
            if (playing == null || _layout == null || playing.Section.Song.Song != _song)
            {
                page.HideCursor();
                _followed = null;
                return;
            }
            var (bar, tick) = playing.Locate(GuitarListener.Now);
            var (line, x) = SheetCursor.Find(_layout, playing.Section.Song.Bars[bar].Measure, tick, _song.Length);
            // Only when the music moves to another line, so that the player can still look at other pages.
            if (line != _followed && line.Page != _page)
            {
                _page = line.Page;
                Refresh();
            }
            _followed = line;
            if (line.Page == _page) page.ShowCursor(x, line.Top, line.Bottom);
            else page.HideCursor();
        }

        void Turn(int by)
        {
            if (_layout == null) return;
            _page = Mathf.Clamp(_page + by, 0, _layout.Pages.Count - 1);
            Refresh();
        }

        void Refresh()
        {
            bool shown = _layout != null;
            message.gameObject.SetActive(!shown);
            page.Show(shown ? _layout.Pages[_page] : null);
            if (shown)
            {
                float scale = Mathf.Min(paperSize.x / _layout.Width, paperSize.y / _layout.Height);
                page.transform.localScale = Vector3.one * scale;
                page.transform.localPosition = new Vector3(-_layout.Width * scale / 2, _layout.Height * scale / 2, page.transform.localPosition.z);
            }
            int pages = shown ? _layout.Pages.Count : 1;
            pageNumber.text = shown ? $"{_page + 1} of {pages}" : "";
            previous.interactable = shown && _page > 0;
            next.interactable = shown && _page < pages - 1;
            view.interactable = _part != null && _part.IsFretted;
            view.GetComponentInChildren<TMP_Text>().text = _view == SheetView.Notes ? "Notes" : _view == SheetView.Tab ? "Tab" : "Notes + tab";
            part.interactable = _song != null && Playable(_song).Count > 1;
            // Names come from files, so they must not be taken for formatting.
            part.GetComponentInChildren<TMP_Text>().text = _part == null ? "Part" : _part.Name.Length > 0 ? _part.Name.Replace("<", "<\u200B") : "Part " + (_song.Parts.IndexOf(_part) + 1);
        }
    }
}
