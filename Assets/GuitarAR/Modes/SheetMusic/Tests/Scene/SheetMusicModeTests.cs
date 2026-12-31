using System.Collections;
using System.Collections.Generic;
using System.Linq;
using GuitarAR.App;
using GuitarAR.Songs;
using NUnit.Framework;
using Oculus.Interaction;
using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UI;

namespace GuitarAR.Modes.SheetMusic.Tests
{
    /// <summary>Runs in the real scene. Any error that is logged fails the test.</summary>
    public class SheetMusicModeTests
    {
        PracticeContext _context;
        PracticeMode _prefab;
        SheetMusicMode _mode;

        IEnumerator Open(Song song)
        {
            PlayerPrefs.DeleteKey("SheetMusic.Size");
            PlayerPrefs.DeleteKey("SheetMusic.View");
            SceneManager.LoadScene("GuitarAR");
            yield return new WaitForSecondsRealtime(2f);
            SongLibrary.SetCurrent(song);
            _context = Object.FindAnyObjectByType<GuitarARApp>().Context;
            _prefab = _context.Modes.Available.Single(m => m.DisplayName == "Sheet music");
            _context.Modes.Start(_prefab);
            _mode = Object.FindAnyObjectByType<SheetMusicMode>();
            yield return new WaitForSecondsRealtime(1f);
        }

        static Song Load(string title) => SongLibrary.List(SongShelf.Classics).Single(e => e.Title == title).Load();

        [UnityTest]
        public IEnumerator ShowsTheChosenSongAndTurnsPages()
        {
            yield return Open(null);
            Assert.IsNull(_mode.Layout);
            StringAssert.Contains("Songs", Text("Text"));

            SongLibrary.SetCurrent(Load("Greensleeves"));
            yield return WaitForLayout(null);
            Assert.Greater(_mode.Layout.Pages.Count, 1);
            Assert.IsFalse(Button("Back").interactable);
            Button("Next").onClick.Invoke();
            Assert.AreEqual(1, _mode.Page);
            StringAssert.StartsWith("2 of", Text("Page number"));
            int bar = _mode.Layout.Lines.First(l => l.Page == 1).FirstMeasure;

            // Another view has other pages, but should stay at the same bar.
            SheetLayout before = _mode.Layout;
            Button("View").onClick.Invoke();
            yield return WaitForLayout(before);
            Assert.IsTrue(_mode.Layout.Lines.Any(l => l.Page == _mode.Page && l.FirstMeasure <= bar && bar < l.FirstMeasure + l.Measures));

            before = _mode.Layout;
            Button("Part").onClick.Invoke();
            yield return WaitForLayout(before);
            Assert.AreEqual("Chords", Button("Part").GetComponentInChildren<TMP_Text>().text);

            before = _mode.Layout;
            SongLibrary.SetCurrent(Load("Ode to Joy"));
            yield return WaitForLayout(before);
            Assert.AreEqual(0, _mode.Page);

            _context.Modes.Stop(_prefab);
            yield return null;
            SongLibrary.SetCurrent(null); // Would fail if the closed mode still listened.
        }

        [UnityTest]
        public IEnumerator CanBeHeldMovedResizedAndLocked()
        {
            yield return Open(Load("Ode to Joy"));
            SheetGrab box = _mode.Box;
            Transform head = _context.Head;
            var grabbable = box.GetComponent<Grabbable>();
            Assert.AreEqual(1.2f, Vector3.Distance(box.transform.position, head.position), 0.05f);
            Assert.Greater(Vector3.Dot(box.transform.forward, head.forward), 0.95f, "readable side towards the player");

            Vector3 hand = box.transform.TransformPoint(new Vector3(0.4f, -0.2f, 0)), held = box.transform.InverseTransformPoint(hand);
            grabbable.ProcessPointerEvent(new PointerEvent(1, PointerEventType.Hover, new Pose(hand, Quaternion.identity)));
            grabbable.ProcessPointerEvent(new PointerEvent(1, PointerEventType.Select, new Pose(hand, Quaternion.identity)));
            Vector3 target = head.position + new Vector3(-1.5f, 0.4f, 0.6f);
            // Every frame, as with a real hand: the box turns by the length of the last frame each time.
            float start = Time.realtimeSinceStartup;
            for (float i = 0; i <= 60; i = (Time.realtimeSinceStartup - start) * 100f)
            {
                // The hand twists as it goes, which must not tilt the music.
                var pose = new Pose(Vector3.Lerp(hand, target, i / 40f), Quaternion.Euler(0, 0, i));
                grabbable.ProcessPointerEvent(new PointerEvent(1, PointerEventType.Move, pose));
                Assert.AreEqual(0, box.transform.right.y, 0.001f, "level all the way");
                yield return null;
            }
            Assert.Less(Vector3.Distance(box.transform.TransformPoint(held), target), 0.001f, "stays in the hand");
            Assert.Greater(Vector3.Dot(box.transform.forward, (box.transform.position - head.position).normalized), 0.98f, "faces the player");

            // A second hand, then twice as far apart.
            Vector3 second = target + Vector3.right * 0.4f;
            grabbable.ProcessPointerEvent(new PointerEvent(2, PointerEventType.Hover, new Pose(second, Quaternion.identity)));
            grabbable.ProcessPointerEvent(new PointerEvent(2, PointerEventType.Select, new Pose(second, Quaternion.identity)));
            grabbable.ProcessPointerEvent(new PointerEvent(2, PointerEventType.Move, new Pose(target + Vector3.right * 0.8f, Quaternion.identity)));
            Assert.AreEqual(2, box.Size, 0.01f);
            foreach (int id in new[] { 1, 2 }) grabbable.ProcessPointerEvent(new PointerEvent(id, PointerEventType.Cancel, Pose.identity));

            Vector3 left = box.transform.position;
            yield return new WaitForSecondsRealtime(0.3f);
            Assert.AreEqual(left, box.transform.position, "stays where it was left");

            Assert.Greater(Interactables(box), 0);
            Button("Lock").onClick.Invoke();
            Assert.AreEqual(0, Interactables(box), "a locked box can't be grabbed");
            Button("Lock").onClick.Invoke();
            Assert.Greater(Interactables(box), 0);

            // The size is kept for next time.
            _context.Modes.Stop(_prefab);
            yield return null;
            _context.Modes.Start(_prefab);
            yield return null;
            Assert.AreEqual(2, Object.FindAnyObjectByType<SheetMusicMode>().Box.Size, 0.01f);
            PlayerPrefs.DeleteKey("SheetMusic.Size");
        }

        /// <summary>How many ways of grabbing the box itself are switched on.</summary>
        static int Interactables(SheetGrab box) =>
            box.GetComponentsInChildren<Oculus.Interaction.HandGrab.HandGrabInteractable>().Length + box.GetComponentsInChildren<RayInteractable>().Count(r => r.transform.parent == box.transform);

        Button Button(string name) => _mode.GetComponentsInChildren<Button>().Single(b => b.name == name);

        string Text(string name) => _mode.GetComponentsInChildren<TMP_Text>().Single(t => t.name == name).text;

        IEnumerator WaitForLayout(SheetLayout before)
        {
            float end = Time.realtimeSinceStartup + 10f;
            while (_mode.Layout == before && Time.realtimeSinceStartup < end) yield return null;
            Assert.AreNotSame(before, _mode.Layout);
        }
    }
}
