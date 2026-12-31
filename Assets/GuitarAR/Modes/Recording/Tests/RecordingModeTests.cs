using System;
using System.Collections;
using System.IO;
using System.Linq;
using GuitarAR.App;
using GuitarAR.Hands;
using GuitarAR.Takes;
using NUnit.Framework;
using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace GuitarAR.Modes.Recording.Tests
{
    /// <summary>Runs in the real scene with a made-up guitarist. Any error that is logged fails the test.</summary>
    public class RecordingModeTests
    {
        const int Rate = 48000;
        string _folder;
        PracticeContext _context;
        PracticeMode _prefab;
        RecordingMode _mode;
        IHandPoseSource _live;
        double _fed;

        IEnumerator Open()
        {
            _folder = Path.Combine(Path.GetTempPath(), "guitar-ar-takes-" + Guid.NewGuid().ToString("N"));
            TakeLibrary.Folder = _folder;
            SceneManager.LoadScene("GuitarAR");
            yield return new WaitForSecondsRealtime(2f);
            _context = Object.FindAnyObjectByType<GuitarARApp>().Context;
            _context.Microphone.UsesDevice = false;
            _context.Hands.Source = _live = new DemoHands();
            AudioListener.volume = 0.01f;
            yield return new WaitForSecondsRealtime(1.2f);
            Assert.IsTrue(Object.FindAnyObjectByType<GiantHandStage>().IsPlaced);
            StartMode();
            yield return null;
        }

        void StartMode()
        {
            _prefab = _context.Modes.Available.Single(m => m.DisplayName == "Recording");
            _context.Modes.Start(_prefab);
            _mode = Object.FindAnyObjectByType<RecordingMode>();
        }

        [TearDown]
        public void PutBack()
        {
            AudioListener.volume = 1f;
            TakeLibrary.Folder = null;
            if (_folder != null && Directory.Exists(_folder)) Directory.Delete(_folder, true);
        }

        /// <summary>Plays from one second to another after the button press, in real time.</summary>
        IEnumerator Perform(double from, double to, Func<bool> until, double patience)
        {
            double start = Time.realtimeSinceStartupAsDouble;
            _fed = 0;
            while (!until() && Time.realtimeSinceStartupAsDouble - start < patience)
            {
                double now = Time.realtimeSinceStartupAsDouble - start;
                var samples = new float[(int)((now - _fed) * Rate)];
                for (int i = 0; i < samples.Length; i++)
                {
                    double t = _fed + (double)i / Rate;
                    samples[i] = i * 7919 % 200 * 0.000005f + (t > from && t < to ? 0.1f * Mathf.Sin((float)t * 1400f) : 0f);
                }
                _fed += (double)samples.Length / Rate;
                if (samples.Length > 0) _context.Microphone.Deliver(samples, Rate);
                yield return null;
            }
        }

        [UnityTest]
        public IEnumerator RecordsReplaysAndDeletes()
        {
            yield return Open();
            Assert.AreEqual("No takes yet", Text("Page"));
            Assert.IsFalse(Button("Play").interactable);

            Press("Record");
            Assert.AreEqual("Finish", Label("Record"));
            yield return Perform(3.5, 6.5, () => Label("Record") == "Record" && Button("Play").interactable, 20);
            StringAssert.Contains("Saved", Text("Status"));
            TakeInfo info = TakeLibrary.List().Single();
            Assert.AreEqual(4.5f, info.seconds, 0.25f, "half a second before, three of playing, one after");
            Assert.IsTrue(info.guitarHeard);
            Assert.IsTrue(File.Exists(Path.Combine(info.Folder, "sound.wav")));

            // Replay: the giant hands show the take until it ends, and then the player again.
            Press("Play");
            Assert.AreEqual("Pause", Label("Play"));
            Assert.IsInstanceOf<TakeHands>(_context.Hands.Source);
            float started = Time.realtimeSinceStartup;
            yield return new WaitForSecondsRealtime(1f);
            Assert.AreEqual(1.0, _mode.Player.Position, 0.35);
            Assert.IsTrue(_context.Hands.Get(Side.Left).IsTracked);
            var stage = Object.FindAnyObjectByType<GiantHandStage>();
            Vector3 middle = (_context.Hands.Get(Side.Left)[HandJoint.Palm].position + _context.Hands.Get(Side.Right)[HandJoint.Palm].position) / 2;
            Assert.Less(Vector3.Distance(middle, stage.PlaySpace.position), 0.2f, "hands belong where the player's were");

            Press("Play");
            double paused = _mode.Player.Position;
            yield return new WaitForSecondsRealtime(0.3f);
            Assert.AreEqual(paused, _mode.Player.Position, 0.02);
            Assert.IsInstanceOf<TakeHands>(_context.Hands.Source, "a paused take can still be looked at");
            Press("Play");
            while (_mode.IsReplaying && Time.realtimeSinceStartup - started < 12) yield return null;
            Assert.AreSame(_live, _context.Hands.Source);
            Assert.AreEqual(info.seconds + 0.3f, Time.realtimeSinceStartup - started, 0.6f);
            Assert.AreEqual("Play", Label("Play"));

            Press("Hands later");
            Assert.AreEqual(info.soundDelay + 0.02f, TakeLibrary.List().Single().soundDelay, 1e-4f);
            Press("Hands earlier");

            // Closing in the middle of a replay gives the hands back, and the take can be opened again.
            Press("Play");
            _context.Modes.Stop(_prefab);
            Assert.AreSame(_live, _context.Hands.Source);
            yield return null;
            StartMode();
            Press("Take 1");
            float end = Time.realtimeSinceStartup + 5;
            while (!Button("Play").interactable && Time.realtimeSinceStartup < end) yield return null;
            Assert.AreEqual(info.seconds, _mode.Player.Take.Seconds, 0.01);

            Press("Delete");
            Assert.AreEqual(1, TakeLibrary.List().Count, "one press only asks");
            Press("Delete");
            Assert.IsEmpty(TakeLibrary.List());
            Assert.IsFalse(Button("Delete").interactable);
        }

        [UnityTest]
        public IEnumerator ClosingWhileRecordingKeepsTheTake()
        {
            yield return Open();
            Press("Record");
            yield return Perform(3.3, 9, () => false, 5);
            _context.Modes.Stop(_prefab);
            float end = Time.realtimeSinceStartup + 5;
            while (TakeLibrary.List().Count == 0 && Time.realtimeSinceStartup < end) yield return null;
            Assert.AreEqual(2.2f, TakeLibrary.List().Single().seconds, 0.4f);
        }

        [UnityTest]
        public IEnumerator SaysSoWhenThereIsNoSound()
        {
            yield return Open();
            Press("Record");
            yield return new WaitForSecondsRealtime(9.5f);
            StringAssert.Contains("No sound from the microphone", Text("Status"));
            Assert.AreEqual("Record", Label("Record"));
            Assert.IsEmpty(TakeLibrary.List());
        }

        Button Button(string name) => _mode.GetComponentsInChildren<Button>(true).Single(b => b.name == name);
        void Press(string name)
        {
            Assert.IsTrue(Button(name).interactable && Button(name).gameObject.activeInHierarchy, name + " can't be pressed");
            Button(name).onClick.Invoke();
        }
        string Label(string name) => Button(name).GetComponentInChildren<TMP_Text>(true).text;
        string Text(string name) => _mode.GetComponentsInChildren<TMP_Text>(true).Single(t => t.name == name).text;
    }
}
