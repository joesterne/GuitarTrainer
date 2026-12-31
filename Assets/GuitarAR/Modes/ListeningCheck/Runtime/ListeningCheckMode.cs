using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using GuitarAR.Listening;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace GuitarAR.Modes.ListeningCheck
{
    /// <summary>
    /// Finds out how well the headset hears a real guitar: the room's noise, each open string, and notes
    /// played along with a click. The last part also measures the sound delay that grading must subtract.
    /// Saves a report and the recording it was made from. Doubles as an example of using the listener and grader.
    /// </summary>
    public sealed class ListeningCheckMode : PracticeMode
    {
        const float QuietSeconds = 3f, StringSeconds = 10f, RingSeconds = 4f;
        const int CountIn = 4, Beats = 12, BeatString = 5;
        const double BeatSeconds = 0.75;
        const float ClickHertz = 7000f;             // The note tracker filters this out, so it can't be mistaken for a note.
        const int MostRecordedSeconds = 150;
        const int EnoughHits = 8;
        const double SteadyEnough = 0.03, LongestDelay = 0.4;

        enum Phase { WaitingForSound, Quiet, Strings, Beats, Done }

        readonly StringBuilder _csv = new StringBuilder("test,expected,heard,cents_or_ms_off,clarity,level_db,seconds\n");
        readonly StringBuilder _summary = new StringBuilder();
        readonly List<float> _recording = new List<float>();
        GuitarListener _listener;
        IDisposable _recorder;
        TMP_Text _panel;
        AudioSource _clicks;
        AudioClip _clickClip;
        NoteGrader _grader;
        DetectedNote _heard;
        Phase _phase;
        int _rate, _string;
        double _phaseStart, _firstBeat, _audioClock = double.MaxValue;
        string _lastGrade = "";

        internal double FirstBeat => _phase == Phase.Beats ? _firstBeat : double.NaN;
        internal bool IsDone => _phase == Phase.Done;
        internal string ReportPath { get; private set; }

        protected override void OnEnter()
        {
            Vector3 facing = Vector3.ProjectOnPlane(Context.Head.forward, Vector3.up);
            if (facing.sqrMagnitude < 0.04f) facing = Vector3.ProjectOnPlane(Context.Head.up, Vector3.up);
            Quaternion rotation = Quaternion.LookRotation(facing);
            transform.SetPositionAndRotation(Context.Head.position + rotation * new Vector3(0f, 0.15f, 1.4f), rotation);
            _panel = MakePanel();
            _clicks = gameObject.AddComponent<AudioSource>();
            _clicks.playOnAwake = false;

            _listener = new GuitarListener(Context.Microphone);
            _listener.NoteStarted += OnNote;
            _recorder = Context.Microphone.Listen(Record);
            Begin(Phase.WaitingForSound);
        }

        protected override void OnExit()
        {
            _listener?.Dispose();
            _recorder?.Dispose();
            if (_clickClip != null) Destroy(_clickClip);
        }

        void Begin(Phase phase)
        {
            _phase = phase;
            _phaseStart = GuitarListener.Now;
        }

        void Record(float[] samples, int rate)
        {
            _rate = rate;
            if (_recording.Count < rate * MostRecordedSeconds) _recording.AddRange(samples);
        }

        void OnNote(DetectedNote note)
        {
            if (_phase == Phase.Strings && _heard == null) _heard = note;
            if (_phase == Phase.Beats) _grader.Hear(note);
        }

        void Update()
        {
            // dspTime moves in steps, so the smallest difference is the one read right after a step.
            _audioClock = Math.Min(_audioClock, GuitarListener.Now - AudioSettings.dspTime);
            double elapsed = GuitarListener.Now - _phaseStart;
            switch (_phase)
            {
                case Phase.WaitingForSound:
                    Show("Listening check", elapsed < 5.0 ? "Waiting for the microphone"
                        : "No sound from the microphone.\nAllow it for this app, and check that it isn't muted.");
                    if (_recording.Count > 0) Begin(Phase.Quiet);
                    break;
                case Phase.Quiet:
                    Show("Keep the strings quiet", "This check records sound, and keeps it on this headset only");
                    if (elapsed >= QuietSeconds) FinishQuiet();
                    break;
                case Phase.Strings:
                    UpdateString(elapsed);
                    break;
                case Phase.Beats:
                    UpdateBeats();
                    break;
            }
        }

        void FinishQuiet()
        {
            float noise = _listener.Tracker.NoiseLevel;
            AddRow("room_noise", "", "", 0f, 0f, noise, QuietSeconds);
            _summary.Append($"Room noise {noise:0} dB\n");
            _string = 6;
            Begin(Phase.Strings);
        }

        void UpdateString(double elapsed)
        {
            int expected = Pitch.StandardTuning[_string - 1];
            string name = Pitch.Name(expected);
            if (_heard == null)
            {
                Show($"Pluck string {_string}, open, and let it ring", $"Expecting {name}\nLevel {_listener.Tracker.Level:0} dB");
                if (elapsed < StringSeconds) return;
                AddRow("open_string", name, "nothing", 0f, 0f, _listener.Tracker.Level, 0.0);
                _summary.Append($"String {_string}: not heard\n");
            }
            else
            {
                double ringing = _heard.Duration > 0.0 ? _heard.Duration : GuitarListener.Now - GuitarListener.InputDelay - _heard.Time;
                Show($"Heard {_heard.Name}, {_heard.Cents:+0;-0;0} cents", "Let it ring");
                if (_heard.Duration <= 0.0 && ringing < RingSeconds) return;
                float off = (_heard.Pitch - expected) * 100f;
                AddRow("open_string", name, _heard.Name, off, _heard.Clarity, _heard.Level, ringing);
                _summary.Append($"String {_string}: {_heard.Name} {off:+0;-0;0} cents, rang {ringing:0.0} s\n");
            }
            _heard = null;
            _string--;
            if (_string > 0) Begin(Phase.Strings);
            else StartBeats();
        }

        void StartBeats()
        {
            const double lead = 1.0;
            _clickClip = MakeClicks();
            _clicks.clip = _clickClip;
            double start = AudioSettings.dspTime + lead;
            _clicks.PlayScheduled(start);
            _firstBeat = start + _audioClock + CountIn * BeatSeconds;

            int note = Pitch.StandardTuning[BeatString - 1];
            // The delay is not known yet, so allow more than the usual lateness.
            _grader = new NoteGrader(Enumerable.Range(0, Beats).Select(i => new ExpectedNote(_firstBeat + i * BeatSeconds, note)),
                new GradingRules { HitWindow = BeatSeconds * 0.48 });
            _grader.Graded += OnGraded;
            Begin(Phase.Beats);
        }

        void UpdateBeats()
        {
            double now = GuitarListener.Now;
            _grader.Advance(now);
            int beat = (int)Math.Floor((now - _firstBeat) / BeatSeconds);
            bool flash = (now - _firstBeat) / BeatSeconds - beat < 0.25;
            string count = beat < 0 ? $"Get ready: {Math.Min(CountIn, -beat)}" : $"{Math.Min(Beats, beat + 1)} of {Beats}";
            Show($"Pluck string {BeatString}, open, exactly with each click", $"{(flash ? "<b>" + count + "</b>" : count)}\n{_lastGrade}");
            if (_grader.IsFinished) Finish();
        }

        void OnGraded(NoteGrade grade)
        {
            _lastGrade = grade.Outcome == NoteOutcome.Correct ? $"{grade.TimingError * 1000.0:+0;-0;0} ms" : grade.Outcome.ToString();
            AddRow("beat", Pitch.Name(grade.Expected.Midi), grade.Played?.Name ?? "nothing", (float)(grade.TimingError * 1000.0),
                grade.Played?.Clarity ?? 0f, grade.Played?.Level ?? 0f, grade.Played?.Duration ?? 0.0);
        }

        void Finish()
        {
            Begin(Phase.Done);
            GradeSummary result = _grader.Summarise();
            double delay = GuitarListener.InputDelay + result.TypicalTimingError;
            bool usable = result.Correct >= EnoughHits && result.TimingSpread <= SteadyEnough && Math.Abs(delay) <= LongestDelay;
            _summary.Append($"Beats: {result.Correct} of {Beats} heard, uneven by {result.TimingSpread * 1000.0:0} ms\n");
            if (usable) GuitarListener.InputDelay = delay;
            _summary.Append(usable ? $"Sound delay set to {delay * 1000.0:0} ms\n" : "Too uneven to measure the sound delay. Try again.\n");
            AddRow("sound_delay", "", usable ? "saved" : "not_saved", (float)(delay * 1000.0), 0f, 0f, result.TimingSpread);

            string saved;
            try
            {
                string folder = Path.Combine(Application.persistentDataPath, "ListeningReports");
                Directory.CreateDirectory(folder);
                string path = Path.Combine(folder, $"listening-{DateTime.Now:yyyyMMdd-HHmmss}");
                File.WriteAllText(path + ".csv", _csv.ToString());
                WavFile.Write(path + ".wav", _recording, _rate);
                ReportPath = path;
                Debug.Log("Listening report saved to " + path);
                saved = "Saved. Copy it to the PC as described in docs/HEADSET_TEST.md";
            }
            catch (Exception e)
            {
                Debug.LogException(e);
                saved = "Could not save the report: " + e.Message;
            }
            _recorder.Dispose();
            _listener.Dispose();
            _panel.text = $"<size=65%>{_summary}{saved}</size>";
        }

        void AddRow(string test, string expected, string heard, float off, float clarity, float level, double seconds) =>
            _csv.AppendLine(string.Format(CultureInfo.InvariantCulture, "{0},{1},{2},{3:0.0},{4:0.00},{5:0.0},{6:0.000}",
                test, expected, heard, off, clarity, level, seconds));

        void Show(string instruction, string detail) => _panel.text = $"{instruction}\n<size=70%>{detail}</size>";

        /// <summary>One clip with every click in it, so that their spacing is exact.</summary>
        static AudioClip MakeClicks()
        {
            const int rate = 48000;
            var samples = new float[(int)((CountIn + Beats) * BeatSeconds * rate)];
            for (int beat = 0; beat < CountIn + Beats; beat++)
            {
                int start = (int)(beat * BeatSeconds * rate), length = rate / 50;
                for (int i = 0; i < length; i++)
                    samples[start + i] = 0.5f * Mathf.Sin(2f * Mathf.PI * ClickHertz * i / rate) * Mathf.Sin(Mathf.PI * i / length);
            }
            AudioClip clip = AudioClip.Create("Clicks", samples.Length, 1, rate, false);
            clip.SetData(samples, 0);
            return clip;
        }

        TMP_Text MakePanel()
        {
            var canvas = new GameObject("Panel", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler));
            canvas.transform.SetParent(transform, false);
            canvas.GetComponent<Canvas>().renderMode = RenderMode.WorldSpace;
            canvas.GetComponent<CanvasScaler>().dynamicPixelsPerUnit = 2;
            var rect = (RectTransform)canvas.transform;
            rect.sizeDelta = new Vector2(1000, 640);
            rect.localScale = Vector3.one * 0.0008f;
            canvas.AddComponent<Image>().color = new Color(0.07f, 0.08f, 0.11f, 0.94f);

            var text = new GameObject("Text", typeof(RectTransform)).AddComponent<TextMeshProUGUI>();
            text.transform.SetParent(rect, false);
            text.rectTransform.anchorMin = Vector2.zero;
            text.rectTransform.anchorMax = Vector2.one;
            text.rectTransform.offsetMin = Vector2.one * 40f;
            text.rectTransform.offsetMax = Vector2.one * -40f;
            text.fontSize = 48;
            text.alignment = TextAlignmentOptions.Center;
            return text;
        }
    }
}
