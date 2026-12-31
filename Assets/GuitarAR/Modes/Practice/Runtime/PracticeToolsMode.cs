using System;
using System.Collections.Generic;
using System.Linq;
using GuitarAR.Listening;
using GuitarAR.Practice;
using GuitarAR.Songs;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace GuitarAR.Modes.Practice
{
    /// <summary>
    /// Practises the chosen song: a few bars round and round, slower, with a metronome, and if wanted waiting
    /// for each right note. Without a song it is a plain metronome. While it plays, the settings are hidden, so
    /// that they can't be pressed by accident and don't cover the sheet music.
    /// </summary>
    public sealed class PracticeToolsMode : PracticeMode
    {
        [Serializable]
        sealed class Stepper
        {
            public Button Less, More;
            public TMP_Text Value;

            public void Listen(Action<int> change)
            {
                Less.onClick.AddListener(() => change(-1));
                More.onClick.AddListener(() => change(1));
            }

            public bool Visible { set { foreach (var part in new Component[] { Less, More, Value }) part.gameObject.SetActive(value); } }
        }

        [SerializeField] GameObject settings;
        [SerializeField] Stepper from, to, speed;
        [SerializeField] Button loop, wait, click, part, metronomeOnly, play, restart, skip;
        [SerializeField] TMP_Text title, message;
        [SerializeField] TabStrip strip;

        const string SpeedKey = "Practice.Speed", WaitKey = "Practice.Wait", ClickKey = "Practice.Click", LoopKey = "Practice.Loop",
            BeatsKey = "Practice.Beats", TempoKey = "Practice.Tempo";
        const int SlowestPercent = 25, FastestPercent = 150, SpeedStep = 5, SlowestTempo = 30, FastestTempo = 240, TempoStep = 2, MostBeats = 12;
        /// <summary>Time to get both hands back on the guitar after pressing Play.</summary>
        const double Ready = 3;
        static readonly Color Off = new Color(0.20f, 0.22f, 0.28f), On = new Color(0.16f, 0.50f, 0.38f);

        readonly List<TimedClick> _clicks = new List<TimedClick>();
        GuitarListener _listener;
        StrumDetector _strums;
        Metronome _metronome;
        Song _chosen;
        PlayedSong _song;
        Part _part;
        PracticeSession _session;
        Step _lit;
        PassResult _result;
        int _first, _last, _resumeAt, _percent, _tempo, _beats, _passes;
        bool _loop, _wait, _click, _metronomeOnly;
        string _problem;

        internal PracticeSession Session => _session;
        internal PassResult LastResult => _result;
        internal Metronome Clicks => _metronome;
        bool IsPlaying => _session != null && _session.Transport.IsRunning;

        protected override void OnEnter()
        {
            Vector3 facing = Vector3.ProjectOnPlane(Context.Head.forward, Vector3.up);
            if (facing.sqrMagnitude < 0.04f) facing = Vector3.ProjectOnPlane(Context.Head.up, Vector3.up);
            // Within reach, and low enough that the strip at the bottom leaves the sheet music in view.
            transform.position = Context.Head.position + Quaternion.LookRotation(facing) * new Vector3(0.05f, -0.24f, 0.6f);
            transform.rotation = Quaternion.LookRotation(transform.position - Context.Head.position);

            _percent = Mathf.Clamp(PlayerPrefs.GetInt(SpeedKey, 100), SlowestPercent, FastestPercent);
            _tempo = Mathf.Clamp(PlayerPrefs.GetInt(TempoKey, 80), SlowestTempo, FastestTempo);
            _beats = Mathf.Clamp(PlayerPrefs.GetInt(BeatsKey, 4), 1, MostBeats);
            _wait = PlayerPrefs.GetInt(WaitKey, 0) == 1;
            _click = PlayerPrefs.GetInt(ClickKey, 1) == 1;
            _loop = PlayerPrefs.GetInt(LoopKey, 1) == 1;

            _metronome = new GameObject("Metronome").AddComponent<Metronome>();
            _metronome.transform.SetParent(transform, false);
            _listener = new GuitarListener(Context.Microphone);
            _strums = new StrumDetector();
            _listener.NoteStarted += note => _session?.Hear(note);
            _listener.PitchRead += _strums.Hear;
            _strums.Strummed += time => _session?.HearStrum(time);

            from.Listen(ChangeFrom);
            to.Listen(ChangeTo);
            speed.Listen(ChangeSpeed);
            loop.onClick.AddListener(() => Toggle(ref _loop, LoopKey));
            wait.onClick.AddListener(() => Toggle(ref _wait, WaitKey));
            click.onClick.AddListener(() => Toggle(ref _click, ClickKey));
            part.onClick.AddListener(NextPart);
            metronomeOnly.onClick.AddListener(() =>
            {
                _metronomeOnly = !_metronomeOnly;
                Open();
            });
            play.onClick.AddListener(() =>
            {
                if (IsPlaying) Pause();
                else Play(_resumeAt);
            });
            restart.onClick.AddListener(() => Play(_first));
            skip.onClick.AddListener(() => _session?.Skip(GuitarListener.Now));

            SongLibrary.CurrentChanged += OnSongChanged;
            OnSongChanged();
        }

        protected override void OnExit()
        {
            SongLibrary.CurrentChanged -= OnSongChanged;
            _listener?.Dispose();
            _session?.Transport.Release();
            _session = null;
            Light(null);
        }

        // The library outlives the scene, which can close without the mode being left first.
        void OnDestroy()
        {
            SongLibrary.CurrentChanged -= OnSongChanged;
            _session?.Transport.Release();
        }

        void OnApplicationPause(bool paused)
        {
            if (paused && IsPlaying) Pause();
        }

        // ---- What to practise ----

        void OnSongChanged()
        {
            _metronomeOnly = SongLibrary.Current == null;
            Open();
        }

        static List<Part> Playable(Song song)
        {
            List<Part> fretted = song.Parts.Where(p => p.IsFretted && p.Notes.Count > 0).ToList();
            if (fretted.Count == 0 && song.GuitarPart != null) fretted.Add(song.GuitarPart);
            return fretted;
        }

        void Open()
        {
            Stop();
            _problem = null;
            if (_metronomeOnly)
            {
                _chosen = Beats(_beats);
                _part = null;
            }
            else
            {
                _chosen = SongLibrary.Current;
                _part = _chosen.GuitarPart;
                if (_part == null) _problem = "This song has no notes to play. The metronome still follows it.";
            }
            _song = new PlayedSong(_chosen);
            if (_song.Duration <= 0) _problem = "This song has no bars to play.";
            _first = _resumeAt = 0;
            _last = Mathf.Max(0, _song.Bars.Count - 1);
            Refresh();
        }

        /// <summary>A metronome is a song of one empty bar that is looped. Its speed sets the tempo.</summary>
        static Song Beats(int beats)
        {
            var song = new Song { Title = "Metronome" };
            song.Measures.Add(new Measure { Length = beats * Song.TicksPerQuarter, Beats = beats, BeatUnit = 4 });
            song.Tempos.Add(new TempoChange(0, 60));
            return song;
        }

        void NextPart()
        {
            List<Part> parts = Playable(_chosen);
            _part = parts[(parts.IndexOf(_part) + 1) % parts.Count];
            Stop();
            Refresh();
        }

        void ChangeFrom(int by)
        {
            if (_metronomeOnly)
            {
                _beats = Mathf.Clamp(_beats + by, 1, MostBeats);
                PlayerPrefs.SetInt(BeatsKey, _beats);
                Open();
                return;
            }
            SetSection(Mathf.Clamp(_first + by, 0, _song.Bars.Count - 1), _last);
        }

        void ChangeTo(int by) => SetSection(_first, Mathf.Clamp(_last + by, 0, _song.Bars.Count - 1));

        void SetSection(int first, int last)
        {
            // One end pushes the other along.
            if (first != _first) last = Mathf.Max(first, last);
            else first = Mathf.Min(first, last);
            _first = _resumeAt = first;
            _last = last;
            Stop();
            Refresh();
        }

        void ChangeSpeed(int by)
        {
            if (_metronomeOnly) PlayerPrefs.SetInt(TempoKey, _tempo = Mathf.Clamp(_tempo + by * TempoStep, SlowestTempo, FastestTempo));
            else PlayerPrefs.SetInt(SpeedKey, _percent = Mathf.Clamp(_percent + by * SpeedStep, SlowestPercent, FastestPercent));
            Refresh();
        }

        void Toggle(ref bool value, string key)
        {
            value = !value;
            PlayerPrefs.SetInt(key, value ? 1 : 0);
            Refresh();
        }

        // ---- Playing ----

        internal void Play(int bar)
        {
            if (_song.Duration <= 0) return;
            Stop();
            _result = null;
            _passes = 0;
            var section = new PracticeSection(_song, _part, _first, _last);
            _session = new PracticeSession(section, _loop || _metronomeOnly, _metronomeOnly ? _tempo / 60.0 : _percent / 100.0, _wait && !_metronomeOnly);
            _session.Transport.Jumped += _metronome.Cancel;
            _session.StepJudged += (pass, step, outcome) => strip.Judge(pass * section.Steps.Count + step, outcome);
            _session.PassFinished += result =>
            {
                _passes++;
                _result = result;
            };
            _session.Start(GuitarListener.Now, bar, _metronomeOnly ? 0 : Ready);
            if (!_metronomeOnly) _session.Transport.MakeCurrent();
            strip.Show(section, _session.Transport.Loop, StringCount, _session.Transport.StartedAt);
            Refresh();
        }

        int StringCount => _part != null && _part.IsFretted ? _part.Tuning.Count : 6;

        /// <summary>Stays at this bar, so that Play goes on from here.</summary>
        void Pause()
        {
            double now = GuitarListener.Now;
            _resumeAt = _session.Transport.Locate(now).bar;
            _session.Transport.Pause(now);
            _metronome.Cancel();
            Light(null);
            Refresh();
        }

        void Stop()
        {
            _session?.Transport.Release();
            _session = null;
            _metronome.Cancel();
            strip.Clear();
            Light(null);
        }

        void Update()
        {
            if (!IsPlaying) return;
            double now = GuitarListener.Now;
            _session.Advance(now);
            SongTransport transport = _session.Transport;

            _clicks.Clear();
            transport.TakeClicks(now, Metronome.Ahead, _clicks);
            // The count-in always clicks, because without it nobody could come in on time.
            if (!_click && !_metronomeOnly) _clicks.RemoveAll(c => c.Time >= transport.TimeOf(transport.StartedAt) - 0.01);
            _metronome.Play(_clicks);

            strip.MoveTo(transport.Position(now));
            Light(_session.Upcoming(now));
            skip.gameObject.SetActive(transport.IsHeld(now));
            message.text = PlayingText(now);
            if (!_session.IsFinished) return;
            transport.Pause(now);
            _resumeAt = _first;
            Light(null);
            Refresh();
        }

        /// <summary>Shows what to play next on the real neck, if the fret overlay is open.</summary>
        void Light(Step step)
        {
            if (step == _lit) return;
            _lit = step;
            Context.Neck.ShowNotes(step?.Notes.Where(n => n.String > 0 && (n.Techniques & Technique.Dead) == 0).Select(n =>
                // Frets in the song count from the capo, but the overlay counts from the nut.
                new FretNote(n.String, n.Fret == 0 ? 0 : n.Fret + _part.Capo, FingerOf(n))));
        }

        static Finger? FingerOf(Note note)
        {
            switch (note.Fret == 0 ? 0 : note.LeftFinger)
            {
                case 1: return Finger.Index;
                case 2: return Finger.Middle;
                case 3: return Finger.Ring;
                case 4: return Finger.Little;
                case 5: return Finger.Thumb;
                default: return null;
            }
        }

        // ---- Words ----

        string PlayingText(double now)
        {
            SongTransport transport = _session.Transport;
            if (transport.IsCountingIn(now)) return "Get ready";
            if (_metronomeOnly) return $"{_tempo} beats a minute";
            if (transport.IsHeld(now) && _session.Upcoming(now) is Step step)
            {
                string wanted = step.Kind == StepKind.Chord ? "Waiting for the chord. Any strum moves on" : "Waiting for " + Describe(step.Notes[0]);
                return _session.LastMistake == null ? wanted : $"{wanted}\n<size=80%>That was {_session.LastMistake.Name}</size>";
            }
            string where = $"Bar {BarName(transport.Locate(now).bar)}";
            if (transport.Loop) where += $", round {transport.PassOf(transport.Position(now)) + 1}";
            return _result == null ? where : $"{where}\n<size=80%>Last round: {Describe(_result)}</size>";
        }

        static string Describe(Note note) =>
            Pitch.Name(note.Pitch) + (note.String == 0 ? "" : $", string {note.String} " + (note.Fret == 0 ? "open" : "fret " + note.Fret));

        internal static string Describe(PassResult result)
        {
            GradeSummary grade = result.Grade;
            if (grade.Judged == 0) return "only chords, which can't be checked yet";
            string text = $"{grade.Correct} of {grade.Judged} notes right" + (result.Waited ? " at the first try" : "");
            if (result.Waited || grade.Correct == 0) return text;
            // Without a measured sound delay, every note would seem late.
            if (GuitarListener.InputDelay <= 0) return text + ". Run Listening check once to have timing judged";
            text += $", {grade.OnTime} on time";
            return grade.TypicalTimingError < -0.03 ? text + ". You tend to rush" : grade.TypicalTimingError > 0.03 ? text + ". You tend to drag" : text;
        }

        /// <summary>Numbered like the sheet music. A bar that is played again says so.</summary>
        internal string BarName(int bar)
        {
            int measure = _song.Bars[bar].Measure, time = 1;
            for (int i = 0; i < bar; i++)
                if (_song.Bars[i].Measure == measure) time++;
            string number = (measure + (_chosen.Measures[0].IsPickup ? 0 : 1)).ToString();
            return time == 1 ? number : $"{number} <size=70%>(repeat{(time == 2 ? "" : " " + (time - 1))})</size>";
        }

        string BarLabel(string word, int bar)
        {
            string section = _chosen.Measures[_song.Bars[bar].Measure].Section;
            return $"{word} bar {BarName(bar)}" + (string.IsNullOrEmpty(section) ? "" : $"\n<size=70%>{Plain(section)}</size>");
        }

        string IdleText()
        {
            if (_problem != null) return _problem;
            if (_metronomeOnly)
                return SongLibrary.Current == null ? "This is a plain metronome.\nTo practise a song, open <b>Songs</b> and choose one." : "This is a plain metronome.";
            if (_result != null) return (_passes > 1 ? $"{_passes} rounds. Last one: " : "") + Describe(_result);
            var hints = new List<string>();
            if (_wait) hints.Add("The music stops at each note until you play it.");
            if (_part.IsFretted && _part.Tuning.Count == 6 && !_part.Tuning.SequenceEqual(FretFinder.StandardTuning))
                hints.Add("Tune to " + string.Join(" ", Enumerable.Reverse(_part.Tuning).Select(Pitch.Name)) + ".");
            if (_part.Capo > 0) hints.Add($"Capo on fret {_part.Capo}.");
            return hints.Count > 0 ? string.Join(" ", hints) : "Choose bars and a speed, then press Play.";
        }

        void Refresh()
        {
            bool playing = IsPlaying, ready = _song.Duration > 0;
            settings.SetActive(!playing);
            skip.gameObject.SetActive(false);
            title.text = Plain(_chosen.Title);
            if (ready)
            {
                from.Value.text = _metronomeOnly ? _beats == 1 ? "1 beat" : $"{_beats} beats" : BarLabel("From", _first);
                to.Value.text = BarLabel("To", _last);
                double written = _metronomeOnly ? 0 : TempoAt(_first);
                speed.Value.text = _metronomeOnly ? $"{_tempo}\n<size=70%>beats a minute</size>"
                    : $"{_percent}%\n<size=70%>{written * _percent / 100:0} beats a minute</size>";
            }
            to.Visible = !_metronomeOnly;
            foreach (Button button in new[] { loop, wait, click }) button.gameObject.SetActive(!_metronomeOnly);
            Show(loop, _loop, "Loop");
            Show(wait, _wait, "Wait for me");
            Show(click, _click, "Metronome");
            Show(metronomeOnly, _metronomeOnly, "Click only");
            metronomeOnly.interactable = SongLibrary.Current != null;

            part.gameObject.SetActive(_part != null);
            if (_part != null)
            {
                part.interactable = Playable(_chosen).Count > 1;
                part.GetComponentInChildren<TMP_Text>().text = _part.Name.Length > 0 ? Plain(_part.Name) : "Part " + (_chosen.Parts.IndexOf(_part) + 1);
            }
            play.interactable = ready;
            play.image.color = playing ? Off : On;
            bool goesOn = !playing && _resumeAt != _first;
            play.GetComponentInChildren<TMP_Text>().text = playing ? "Stop" : goesOn ? "Go on" : "Play";
            restart.gameObject.SetActive(goesOn);
            message.text = playing ? "Get ready" : IdleText();
            // A look at what is about to be played. After a stop, the strip stays where the music was.
            if (_session == null && ready) strip.Show(new PracticeSection(_song, _part, _first, _last), _loop || _metronomeOnly, StringCount, 0);
        }

        double TempoAt(int bar)
        {
            int tick = _chosen.Measures[_song.Bars[bar].Measure].Start;
            double tempo = _chosen.Tempos[0].QuartersPerMinute;
            foreach (TempoChange change in _chosen.Tempos)
                if (change.Tick <= tick) tempo = change.QuartersPerMinute;
            return tempo;
        }

        static void Show(Button button, bool on, string label)
        {
            button.image.color = on ? On : Off;
            button.GetComponentInChildren<TMP_Text>().text = on ? label + ": on" : label + ": off";
        }

        /// <summary>Names come from files, so they must not be taken for formatting.</summary>
        static string Plain(string text) => text.Replace("<", "<\u200B");
    }
}
