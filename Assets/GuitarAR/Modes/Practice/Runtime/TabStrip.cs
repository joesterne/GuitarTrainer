using System.Collections.Generic;
using GuitarAR.Listening;
using GuitarAR.Practice;
using GuitarAR.Songs;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace GuitarAR.Modes.Practice
{
    /// <summary>
    /// Tab that moves past a fixed line as the music plays. Notes turn green or orange once they are judged.
    /// All notes hang from one object that slides, so only notes that come into view cost anything.
    /// </summary>
    sealed class TabStrip : MonoBehaviour
    {
        [SerializeField] RectTransform window, content;
        [SerializeField] Image note, barLine;
        [SerializeField] RectTransform[] strings;
        [SerializeField] RectTransform playhead;
        [SerializeField, Tooltip("Pixels for a quarter note.")] float quarter = 150;

        static readonly Color Ahead = new Color(0.22f, 0.42f, 0.72f), Right = new Color(0.16f, 0.60f, 0.36f),
            Wrong = new Color(0.85f, 0.42f, 0.12f), Unjudged = new Color(0.36f, 0.39f, 0.46f);
        const float KeptBehind = 0.05f;

        sealed class Shown
        {
            public Image Image;
            public double Position;
            public int Step = -1;
        }

        readonly List<Shown> _notes = new List<Shown>(), _bars = new List<Shown>();
        readonly Stack<Shown> _spareNotes = new Stack<Shown>(), _spareBars = new Stack<Shown>();
        PracticeSection _section;
        bool _loop;
        int _strings, _nextStep, _nextBar;
        float _scale;
        double _shownAt;

        float PlayheadX => playhead.anchoredPosition.x;

        /// <summary>How many notes are in view.</summary>
        internal int Count => _notes.Count;

        public void Show(PracticeSection section, bool loop, int stringCount, double from)
        {
            Clear();
            _section = section;
            _loop = loop;
            _strings = Mathf.Clamp(stringCount, 1, strings.Length);
            for (int i = 0; i < strings.Length; i++)
            {
                strings[i].gameObject.SetActive(i < _strings);
                strings[i].anchoredPosition = new Vector2(0, Y(i + 1));
            }
            // Even spacing within a tempo. After a tempo change the notes come closer or farther, like the beats do.
            Song song = section.Song.Song;
            int start = song.Measures[section.Song.Bars[section.FirstBar].Measure].Start;
            double perQuarter = song.Tempos[0].SecondsPerTick;
            foreach (TempoChange tempo in song.Tempos)
                if (tempo.Tick <= start) perQuarter = tempo.SecondsPerTick;
            _scale = (float)(quarter / (perQuarter * Song.TicksPerQuarter));

            _nextStep = _nextBar = 0;
            while (_nextStep < section.Steps.Count && section.Steps[_nextStep].At < from - 1e-6) _nextStep++;
            while (_nextBar < Bars && section.StartOf(section.FirstBar + _nextBar) < from - 1e-6) _nextBar++;
            _shownAt = from;
            MoveTo(from, true);
        }

        public void Clear()
        {
            foreach (Shown shown in _notes) Put(shown, _spareNotes);
            foreach (Shown shown in _bars) Put(shown, _spareBars);
            _notes.Clear();
            _bars.Clear();
            _section = null;
        }

        int Bars => _section.LastBar - _section.FirstBar + 1;

        float Y(int line) => -window.rect.height * (line - 0.5f) / _strings;

        public void MoveTo(double position, bool atOnce = false)
        {
            if (_section == null) return;
            // The music jumps on a little when a held note is let go, which should look like a quick slide.
            double behind = position - _shownAt;
            _shownAt = atOnce || behind < 0 || behind > 1.5 ? position : position - behind * Mathf.Exp(-Time.unscaledDeltaTime * 25);
            content.anchoredPosition = new Vector2(PlayheadX - (float)(_shownAt * _scale), 0);

            double first = _shownAt - (PlayheadX + 40) / _scale, last = _shownAt + (window.rect.width - PlayheadX - 24) / _scale;
            Retire(_notes, _spareNotes, _shownAt - (PlayheadX - 24) / _scale);
            Retire(_bars, _spareBars, first + KeptBehind);

            int steps = _section.Steps.Count;
            for (; steps > 0 && (_loop || _nextStep < steps); _nextStep++)
            {
                double at = _nextStep / steps * _section.Length + _section.Steps[_nextStep % steps].At;
                if (at > last) break;
                AddStep(_section.Steps[_nextStep % steps], _nextStep, at);
            }
            for (; _loop || _nextBar < Bars; _nextBar++)
            {
                double at = _nextBar / Bars * _section.Length + _section.StartOf(_section.FirstBar + _nextBar % Bars);
                if (at > last) break;
                Shown line = Take(_spareBars, barLine);
                line.Position = at;
                // Just left of the first note. The start of the loop is brighter.
                line.Image.rectTransform.anchoredPosition = new Vector2((float)(at * _scale) - 26, 0);
                line.Image.color = new Color(1, 1, 1, _nextBar % Bars == 0 ? 0.9f : 0.3f);
                _bars.Add(line);
            }
        }

        void AddStep(Step step, int index, double at)
        {
            for (int i = 0; i < step.Notes.Count; i++)
            {
                Note source = step.Notes[i];
                Shown shown = Take(_spareNotes, note);
                shown.Position = at;
                shown.Step = index;
                bool placed = source.String >= 1 && source.String <= _strings;
                int line = placed ? source.String : Mathf.Clamp(step.Notes.Count - i, 1, _strings);
                shown.Image.rectTransform.anchoredPosition = new Vector2((float)(at * _scale), Y(line));
                shown.Image.color = step.Kind == StepKind.Unjudged ? Unjudged : Ahead;
                shown.Image.GetComponentInChildren<TMP_Text>().text =
                    (source.Techniques & Technique.Dead) != 0 ? "X" : placed ? source.Fret.ToString() : Pitch.Name(source.Pitch);
                _notes.Add(shown);
            }
        }

        /// <param name="step">Counts on with each time round.</param>
        public void Judge(int step, NoteOutcome outcome)
        {
            foreach (Shown shown in _notes)
                if (shown.Step == step)
                    shown.Image.color = outcome == NoteOutcome.Correct ? Right : outcome == NoteOutcome.Skipped ? Unjudged : Wrong;
        }

        static Shown Take(Stack<Shown> spare, Image template)
        {
            Shown shown = spare.Count > 0 ? spare.Pop() : new Shown { Image = Instantiate(template, template.transform.parent) };
            shown.Image.gameObject.SetActive(true);
            return shown;
        }

        static void Put(Shown shown, Stack<Shown> spare)
        {
            shown.Image.gameObject.SetActive(false);
            spare.Push(shown);
        }

        static void Retire(List<Shown> shown, Stack<Shown> spare, double before)
        {
            for (int i = shown.Count - 1; i >= 0; i--)
            {
                if (shown[i].Position >= before) continue;
                Put(shown[i], spare);
                shown.RemoveAt(i);
            }
        }
    }
}
