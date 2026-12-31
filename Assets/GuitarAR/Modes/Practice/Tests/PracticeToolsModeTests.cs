using System;
using System.Collections;
using System.Linq;
using GuitarAR.App;
using GuitarAR.Listening;
using GuitarAR.Practice;
using GuitarAR.Songs;
using NUnit.Framework;
using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace GuitarAR.Modes.Practice.Tests
{
    /// <summary>
    /// Runs in the real scene, with a made-up guitarist instead of the microphone. Any error that is logged
    /// fails the test.
    /// </summary>
    public class PracticeToolsModeTests
    {
        const int Rate = 48000;

        PracticeContext _context;
        PracticeMode _prefab;
        PracticeToolsMode _mode;
        double _struck = double.NegativeInfinity, _frequency, _heardUntil, _savedDelay;

        [SetUp]
        public void SetUp()
        {
            _savedDelay = GuitarListener.InputDelay;
            GuitarListener.InputDelay = 0;
            foreach (string key in new[] { "Speed", "Wait", "Click", "Loop", "Beats", "Tempo" }) PlayerPrefs.DeleteKey("Practice." + key);
        }

        [TearDown]
        public void TearDown()
        {
            GuitarListener.InputDelay = _savedDelay;
            foreach (string key in new[] { "Speed", "Wait", "Click", "Loop", "Beats", "Tempo" }) PlayerPrefs.DeleteKey("Practice." + key);
        }

        IEnumerator Open(Song song)
        {
            SceneManager.LoadScene("GuitarAR");
            yield return new WaitForSecondsRealtime(1.5f);
            SongLibrary.SetCurrent(song);
            _context = Object.FindAnyObjectByType<GuitarARApp>().Context;
            _context.Microphone.UsesDevice = false;
            _prefab = _context.Modes.Available.Single(m => m.DisplayName == "Practice");
            _context.Modes.Start(_prefab);
            _mode = Object.FindAnyObjectByType<PracticeToolsMode>();
            _heardUntil = GuitarListener.Now;
            yield return null;
        }

        static Song Load(string title) => SongLibrary.List(SongShelf.Classics).Single(e => e.Title == title).Load();

        [UnityTest, Timeout(60000)]
        public IEnumerator LoopsTheChosenBarsSlowlyAndWaitsForEachNote()
        {
            yield return Open(Load("Ode to Joy"));
            for (int i = 0; i < 40; i++) Press("To less");
            StringAssert.Contains("To bar 1", Text("To"));
            Press("From more");
            StringAssert.Contains("From bar 2", Text("From"));
            StringAssert.Contains("To bar 2", Text("To"), "the end is pushed along");
            for (int i = 0; i < 4; i++) Press("Speed less");
            StringAssert.StartsWith("80%", Text("Speed"));
            Press("Wait for me");

            Press("Play");
            Assert.IsFalse(Has("Speed"), "settings are hidden while playing");
            SongTransport transport = SongTransport.Current;
            Assert.AreEqual(0.8, transport.Speed, 1e-9);
            PracticeSection section = transport.Section;
            Step first = _mode.Session.Upcoming(GuitarListener.Now);
            Assert.AreEqual(section.Steps[0], first);

            // Holds at the first note, and lights it up on the neck.
            yield return Listen(() => transport.IsHeld(GuitarListener.Now), 8);
            Assert.AreEqual(first.Notes.Count, _context.Neck.Notes.Count);
            Assert.AreEqual(first.Notes[0].Fret, _context.Neck.Notes[0].Fret);
            Assert.GreaterOrEqual(_mode.Clicks.Played, 4, "the count-in");
            Assert.Greater(Object.FindAnyObjectByType<TabStrip>().Count, 0);

            // Plays the bar twice, a little late each time.
            foreach (Step step in section.Steps.Concat(section.Steps))
            {
                if (step.Kind != StepKind.Single)
                {
                    Assert.Fail("this bar should have a plain melody");
                    yield break;
                }
                yield return Listen(() => transport.IsHeld(GuitarListener.Now), 5);
                double hold = transport.Hold;
                Strike(GuitarListener.Now, step.Notes[0].Pitch);
                yield return Listen(() => transport.Hold > hold, 2);
            }
            Assert.AreEqual(section.Steps.Count, _mode.LastResult.Grade.Correct);
            Assert.IsTrue(_mode.LastResult.Waited);

            // A wrong note is named, and the player can move on without the right one.
            yield return Listen(() => transport.IsHeld(GuitarListener.Now), 5);
            Strike(GuitarListener.Now, section.Steps[0].Notes[0].Pitch + 1);
            yield return Listen(() => _mode.Session.LastMistake != null, 2);
            yield return null;
            StringAssert.Contains("That was " + Pitch.Name(section.Steps[0].Notes[0].Pitch + 1), Text("Message"));
            Press("Skip note");
            Assert.IsNull(_mode.Session.LastMistake);

            Press("Play");
            Assert.IsFalse(transport.IsRunning);
            Assert.IsNull(_context.Neck.Notes);
            Assert.IsTrue(Has("Speed"));
            _context.Modes.Stop(_prefab);
            Assert.IsNull(SongTransport.Current);
            yield return null;
            SongLibrary.SetCurrent(null); // Would fail if the closed mode still listened.
        }

        [UnityTest, Timeout(60000)]
        public IEnumerator SheetMusicFollowsAndTurnsItsPage()
        {
            yield return Open(Load("Greensleeves"));
            PracticeMode sheet = _context.Modes.Available.Single(m => m.DisplayName == "Sheet music");
            _context.Modes.Start(sheet);
            yield return new WaitForSecondsRealtime(1.5f);
            Assert.IsNull(GameObject.Find("Cursor"), "nothing plays yet");
            string PageNumber() => Object.FindObjectsByType<TMP_Text>(FindObjectsInactive.Exclude).Single(t => t.name == "Page number").text;
            StringAssert.StartsWith("1 of", PageNumber());

            _mode.Play(0);
            yield return new WaitForSecondsRealtime(4f);
            GameObject cursor = GameObject.Find("Cursor");
            float before = cursor.transform.localPosition.x;
            yield return new WaitForSecondsRealtime(0.5f);
            Assert.Greater(cursor.transform.localPosition.x, before);

            _mode.Play(SongTransport.Current.Section.LastBar);
            yield return new WaitForSecondsRealtime(0.3f);
            string[] page = PageNumber().Split(new[] { " of " }, StringSplitOptions.None);
            Assert.AreEqual(page[1], page[0], "turned to the last page");
            _context.Modes.Stop(_prefab);
            yield return null;
            Assert.IsNull(GameObject.Find("Cursor"));
            _context.Modes.Stop(sheet);
        }

        [UnityTest, Timeout(30000)]
        public IEnumerator IsAPlainMetronomeWithoutASong()
        {
            yield return Open(null);
            StringAssert.StartsWith("80", Text("Speed"));
            for (int i = 0; i < 20; i++) Press("Speed more");
            StringAssert.StartsWith("120", Text("Speed"));
            Press("From less");
            Assert.AreEqual("3 beats", Text("From"));
            Assert.IsFalse(Has("To"));
            Press("Play");
            yield return new WaitForSecondsRealtime(3f);
            Assert.AreEqual(6, _mode.Clicks.Played, 1);
            Assert.IsNull(SongTransport.Current, "there is no song for others to follow");

            // Choosing a song switches over to it.
            SongLibrary.SetCurrent(Load("Ode to Joy"));
            Assert.AreEqual("Ode to Joy", Text("Title"));
            _context.Modes.Stop(_prefab);
        }

        /// <summary>Feeds the listener with sound, frame by frame, until something happens.</summary>
        IEnumerator Listen(Func<bool> until, float seconds)
        {
            double giveUp = GuitarListener.Now + seconds;
            while (!until())
            {
                Assert.Less(GuitarListener.Now, giveUp, "took too long. The panel says: " + Text("Message"));
                double now = GuitarListener.Now;
                var samples = new float[(int)((now - _heardUntil) * Rate)];
                for (int i = 0; i < samples.Length; i++) samples[i] = Sound(_heardUntil + (double)i / Rate);
                _heardUntil += (double)samples.Length / Rate;
                if (samples.Length > 0) _context.Microphone.Deliver(samples, Rate);
                yield return null;
            }
        }

        void Strike(double time, int midi)
        {
            _struck = time;
            _frequency = Pitch.ToFrequency(midi);
        }

        float Sound(double time)
        {
            double t = time - _struck;
            if (t < 0 || t > 0.4) return 0;
            double sum = 0;
            for (int k = 1; k <= 6; k++) sum += Math.Sin(2 * Math.PI * _frequency * k * t) * Math.Exp(-(1.0 + k) * t) / k;
            return (float)(0.08 * sum * Math.Min(1, (0.4 - t) / 0.03));
        }

        void Press(string button) => _mode.GetComponentsInChildren<Button>().Single(b => b.name == button).onClick.Invoke();
        bool Has(string text) => _mode.GetComponentsInChildren<TMP_Text>().Any(t => t.name == text);
        string Text(string name) => _mode.GetComponentsInChildren<TMP_Text>().Single(t => t.name == name).text;
    }
}
