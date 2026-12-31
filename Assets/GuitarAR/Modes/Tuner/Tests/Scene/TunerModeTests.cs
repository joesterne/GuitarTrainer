using System;
using System.Collections;
using System.Linq;
using GuitarAR.App;
using GuitarAR.Listening;
using NUnit.Framework;
using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace GuitarAR.Modes.Tuner.Tests
{
    /// <summary>Runs in the real scene with a made-up guitarist. Any error that is logged fails the test.</summary>
    public class TunerModeTests
    {
        const int Rate = 48000;
        PracticeContext _context;
        PracticeMode _prefab;
        TunerMode _mode;
        int _savedTuning;

        [SetUp]
        public void SetUp()
        {
            _savedTuning = PlayerPrefs.GetInt("Tuner.Tuning", 0);
            PlayerPrefs.SetInt("Tuner.Tuning", 0);
        }

        [TearDown]
        public void TearDown() => PlayerPrefs.SetInt("Tuner.Tuning", _savedTuning);

        IEnumerator Open()
        {
            SceneManager.LoadScene("GuitarAR");
            yield return null;
            yield return null;
            _context = Object.FindAnyObjectByType<GuitarARApp>().Context;
            _context.Microphone.UsesDevice = false;
            _prefab = _context.Modes.Available.Single(m => m.DisplayName == "Tuner");
            Start();
        }

        void Start()
        {
            _context.Modes.Start(_prefab);
            _mode = Object.FindObjectsByType<TunerMode>(FindObjectsInactive.Exclude).Last();
        }

        /// <summary>Delivers sound in real time, a frame at a time.</summary>
        IEnumerator Pluck(double midi, double seconds)
        {
            double frequency = Pitch.ToFrequency(midi), start = GuitarListener.Now;
            int sent = 0;
            while (sent < seconds * Rate)
            {
                yield return null;
                var samples = new float[(int)((GuitarListener.Now - start) * Rate) - sent];
                for (int i = 0; i < samples.Length; i++, sent++)
                {
                    double t = (double)sent / Rate, sum = 0.0;
                    for (int k = 1; k <= 6; k++) sum += Math.Sin(2.0 * Math.PI * frequency * k * t) * Math.Exp(-0.4 * k * t) / k;
                    samples[i] = (float)(0.08 * sum);
                }
                _context.Microphone.Deliver(samples, Rate);
            }
        }

        [UnityTest]
        public IEnumerator ShowsHowFarAStringIsFromItsNote()
        {
            yield return Open();
            yield return Pluck(39.8, 1.2);
            Assert.AreEqual("String 6", Text("String"));
            Assert.AreEqual("E", Text("Note"));
            Assert.AreEqual(-20f, float.Parse(Text("Offset").Split('<')[0]), 2f);
            StringAssert.Contains("Tighten", Text("Status"));
            RectTransform needle = _mode.GetComponentsInChildren<RectTransform>().Single(r => r.name == "Needle");
            Assert.AreEqual(-184f, needle.anchoredPosition.x, 20f);

            yield return Pluck(40.0, 1.5);
            Assert.AreEqual("In tune", Text("Offset"));

            yield return Pluck(45.3, 1.2);
            Assert.AreEqual("String 5", Text("String"));
            StringAssert.Contains("Loosen", Text("Status"));
            Assert.IsTrue(_mode.Tuner[6].InTune, "the first result is remembered");
        }

        [UnityTest]
        public IEnumerator AStringCanBeChosenAndTheTuningIsRemembered()
        {
            yield return Open();
            Press("String 2");
            yield return Pluck(55.0, 1.0);
            Assert.AreEqual("String 2", Text("String"));
            StringAssert.Contains("Is this string 2?", Text("Status"));
            Press("Find string");
            Assert.AreEqual(0, _mode.Tuner.Only);

            Press(">");
            Assert.AreEqual("Drop D", Text("Tuning"));
            Assert.IsFalse(_mode.Tuner[2].Heard);
            _context.Modes.Stop(_prefab);
            yield return null;
            Start();
            Assert.AreEqual("Drop D", Text("Tuning"));
            Press("<");
            Press("<");
            Assert.AreEqual("DADGAD", Text("Tuning"));
        }

        [UnityTest]
        public IEnumerator SaysWhenThereIsNoSoundAndLetsGoOfTheMicrophone()
        {
            yield return Open();
            yield return new WaitForSecondsRealtime(5.5f);
            StringAssert.Contains("No sound", Text("Status"));
            yield return Pluck(50.0, 0.8);
            StringAssert.DoesNotContain("No sound", Text("Status"));

            StringTuner tuner = _mode.Tuner;
            _context.Modes.Stop(_prefab);
            yield return Pluck(64.0, 0.8);
            Assert.IsFalse(tuner[1].Heard);
        }

        // The panel's own texts come before those of the six strings.
        string Text(string name) => _mode.GetComponentsInChildren<TMP_Text>().First(t => t.name == name).text;
        void Press(string name) => _mode.GetComponentsInChildren<Button>().Single(b => b.name == name).onClick.Invoke();
    }
}
