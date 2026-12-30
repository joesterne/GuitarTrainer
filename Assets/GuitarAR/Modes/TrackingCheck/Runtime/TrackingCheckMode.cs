using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using TMPro;
using UnityEngine;

namespace GuitarAR.Modes.TrackingCheck
{
    /// <summary>
    /// Walks the player through real playing positions and measures how well the headset sees each
    /// hand, with Fast Motion Mode off and then on. Saves a CSV file that can be copied to a PC.
    /// </summary>
    public sealed class TrackingCheckMode : PracticeMode
    {
        static readonly (string id, string instruction)[] Steps =
        {
            ("no_guitar", "No guitar: hold both hands up and wiggle your fingers"),
            ("open_chords", "Open chords near the headstock: change between G, C and D"),
            ("barre_fret_5", "Barre chord at fret 5: press, relax, repeat"),
            ("high_frets", "Single notes around fret 12"),
            ("fast_strum", "Strum fast on any chord"),
            ("fingerpick", "Fingerpick slowly on any chord")
        };

        const float ReadySeconds = 5f, MeasureSeconds = 10f;

        [SerializeField] TMP_Text panel;

        readonly TrackingQuality[] _quality = new TrackingQuality[2];
        readonly StringBuilder _csv = new StringBuilder();
        readonly List<(string step, bool fast, float left, float right)> _summary = new List<(string, bool, float, float)>();
        bool _originalFastMotion;
        int _step;
        float _timer;
        bool _measuring, _finished;

        int TotalSteps => Steps.Length * 2;
        bool FastPass => _step >= Steps.Length;

        protected override void OnEnter()
        {
            _originalFastMotion = Context.TrackingOptions.FastMotion;
            _csv.AppendLine("step,fast_motion,hand," + TrackingQuality.CsvHeader);

            Vector3 facing = Vector3.ProjectOnPlane(Context.Head.forward, Vector3.up);
            if (facing.sqrMagnitude < 0.04f) facing = Vector3.ProjectOnPlane(Context.Head.up, Vector3.up);
            Quaternion rotation = Quaternion.LookRotation(facing);
            transform.SetPositionAndRotation(Context.Head.position + rotation * new Vector3(0f, 0.15f, 1.4f), rotation);

            Context.Hands.FrameUpdated += Measure;
            BeginStep(0);
        }

        protected override void OnExit()
        {
            Context.Hands.FrameUpdated -= Measure;
            Context.TrackingOptions.FastMotion = _originalFastMotion;
        }

        void BeginStep(int step)
        {
            _step = step;
            _measuring = false;
            _timer = ReadySeconds;
            Context.TrackingOptions.FastMotion = FastPass;
        }

        void Update()
        {
            if (_finished) return;
            _timer -= Time.unscaledDeltaTime;
            string instruction = Steps[_step % Steps.Length].instruction;
            panel.text = $"<size=70%>Step {_step + 1} of {TotalSteps}, fast motion {(FastPass ? "on" : "off")}</size>\n" +
                         $"{instruction}\n<size=80%>{(_measuring ? "Measuring" : "Get ready")}: {Mathf.CeilToInt(Mathf.Max(0f, _timer))}</size>";
            if (_timer > 0f) return;

            if (!_measuring)
            {
                _quality[0] = new TrackingQuality();
                _quality[1] = new TrackingQuality();
                _measuring = true;
                _timer = MeasureSeconds;
                return;
            }

            SaveStep();
            if (_step + 1 < TotalSteps) BeginStep(_step + 1);
            else Finish();
        }

        void Measure()
        {
            if (!_measuring || _finished) return;
            _quality[0].Add(Context.Hands.GetRaw(Side.Left));
            _quality[1].Add(Context.Hands.GetRaw(Side.Right));
        }

        void SaveStep()
        {
            string id = Steps[_step % Steps.Length].id;
            for (int h = 0; h < 2; h++)
                _csv.AppendLine($"{id},{(FastPass ? 1 : 0)},{(Side)h},{_quality[h].ToCsv()}");
            _summary.Add((id, FastPass, _quality[0].HighConfidenceShare, _quality[1].HighConfidenceShare));
        }

        void Finish()
        {
            _finished = true;
            _measuring = false;

            string saved;
            try
            {
                string folder = Path.Combine(Application.persistentDataPath, "TrackingReports");
                Directory.CreateDirectory(folder);
                string path = Path.Combine(folder, $"tracking-{DateTime.Now:yyyyMMdd-HHmmss}.csv");
                File.WriteAllText(path, _csv.ToString());
                saved = "Saved. Copy it to the PC as described in docs/HEADSET_TEST.md";
                Debug.Log("Tracking report saved to " + path);
            }
            catch (Exception e)
            {
                Debug.LogException(e);
                saved = "Could not save the report: " + e.Message;
            }

            var sb = new StringBuilder("<size=80%>Share of time the headset was sure of each hand\n<size=65%>");
            foreach (var row in _summary)
                sb.Append($"{row.step.Replace('_', ' ')}{(row.fast ? ", fast" : "")}: left {row.left:P0}, right {row.right:P0}\n");
            panel.text = sb.Append(saved).Append("</size></size>").ToString();
        }
    }
}
