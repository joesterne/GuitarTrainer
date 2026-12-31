using System;
using System.Collections;
using System.IO;
using System.Linq;
using GuitarAR.App;
using GuitarAR.Listening;
using GuitarAR.Modes.ListeningCheck;
using NUnit.Framework;
using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

namespace GuitarAR.Tests
{
    /// <summary>Runs the whole check in the real scene, with a made-up guitarist instead of the microphone.</summary>
    public class ListeningCheckTests
    {
        const int Rate = 48000;
        const double Delay = 0.12;

        double _savedDelay, _struck = double.NegativeInfinity, _frequency;

        [SetUp]
        public void SetUp()
        {
            _savedDelay = GuitarListener.InputDelay;
            GuitarListener.InputDelay = 0.0;
        }

        [TearDown]
        public void TearDown() => GuitarListener.InputDelay = _savedDelay;

        [UnityTest, Timeout(90000)]
        public IEnumerator HearsEveryStringAndMeasuresTheDelay()
        {
            SceneManager.LoadScene("GuitarAR");
            yield return null;
            yield return null;
            PracticeContext context = Object.FindAnyObjectByType<GuitarARApp>().Context;
            context.Microphone.UsesDevice = false;
            PracticeMode prefab = context.Modes.Available.Single(m => m.DisplayName == "Listening check");
            context.Modes.Start(prefab);
            var check = Object.FindAnyObjectByType<ListeningCheckMode>();
            var panel = check.GetComponentInChildren<TMP_Text>();

            double heardUntil = GuitarListener.Now, giveUp = heardUntil + 70.0;
            int nextString = 6, nextBeat = 0;
            while (!check.IsDone && GuitarListener.Now < giveUp)
            {
                double now = GuitarListener.Now;
                if (nextString > 0 && (panel.text ?? "").StartsWith($"Pluck string {nextString}, open, and"))
                    Strike(now, Pitch.StandardTuning[--nextString]);
                double beat = check.FirstBeat + nextBeat * 0.75 + Delay;
                if (nextBeat < 12 && now >= beat)
                {
                    Strike(beat, Pitch.StandardTuning[4]);
                    nextBeat++;
                }
                var samples = new float[(int)((now - heardUntil) * Rate)];
                for (int i = 0; i < samples.Length; i++) samples[i] = Sound(heardUntil + (double)i / Rate);
                heardUntil += (double)samples.Length / Rate;
                if (samples.Length > 0) context.Microphone.Deliver(samples, Rate);
                yield return null;
            }

            Assert.IsTrue(check.IsDone, panel.text);
            string[] rows = File.ReadAllLines(check.ReportPath + ".csv");
            long recorded = new FileInfo(check.ReportPath + ".wav").Length;
            File.Delete(check.ReportPath + ".csv");
            File.Delete(check.ReportPath + ".wav");

            string report = string.Join("\n", rows);
            string[][] strings = rows.Where(r => r.StartsWith("open_string")).Select(r => r.Split(',')).ToArray();
            CollectionAssert.AreEqual(new[] { "E2", "A2", "D3", "G3", "B3", "E4" }, strings.Select(r => r[2]), report);
            Assert.GreaterOrEqual(rows.Count(r => r.StartsWith("beat,A2,A2")), 11, report);
            Assert.AreEqual(Delay, GuitarListener.InputDelay, 0.03, report);
            Assert.Greater(recorded, Rate * 2 * 10, "at least ten seconds of 16-bit sound");
            context.Modes.Stop(prefab);
        }

        void Strike(double time, int midi)
        {
            _struck = time;
            _frequency = Pitch.ToFrequency(midi);
        }

        float Sound(double time)
        {
            double t = time - _struck;
            if (t < 0.0 || t > 0.6) return 0f;
            double sum = 0.0;
            for (int k = 1; k <= 6; k++) sum += Math.Sin(2.0 * Math.PI * _frequency * k * t) * Math.Exp(-(1.0 + k) * t) / k;
            return (float)(0.08 * sum * Math.Min(1.0, (0.6 - t) / 0.03));
        }
    }
}
