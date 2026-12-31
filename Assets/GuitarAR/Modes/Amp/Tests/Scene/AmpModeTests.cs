using System;
using System.Collections;
using System.Linq;
using GuitarAR.App;
using NUnit.Framework;
using Oculus.Interaction;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace GuitarAR.Modes.Amp.Tests
{
    /// <summary>Runs in the real scene. Any error that is logged fails the test.</summary>
    public class AmpModeTests
    {
        /// <summary>A guitarist in real time: quiet, then three seconds of playing, then quiet.</summary>
        sealed class Player : IAmpInput
        {
            readonly int _rate;
            readonly System.Diagnostics.Stopwatch _clock = System.Diagnostics.Stopwatch.StartNew();
            int _at;
            public static bool Closed;

            public Player(int rate)
            {
                _rate = rate;
                Closed = false;
            }

            public int Read(float[] into, int count)
            {
                int ready = Math.Min(count, (int)(_clock.Elapsed.TotalSeconds * _rate) - _at);
                for (int i = 0; i < ready; i++, _at++)
                {
                    float t = _at / (float)_rate;
                    into[i] = (_at * 7919 % 200 - 100) * 0.00001f + (t > 2 && t < 5 ? 0.1f * MathF.Sin(t * 1400) : 0);
                }
                return Math.Max(0, ready);
            }

            public void Dispose() => Closed = true;
        }

        PracticeContext _context;
        PracticeMode _prefab;
        AmpMode _mode;

        IEnumerator Open()
        {
            PlayerPrefs.DeleteKey("Amp.Settings");
            yield return Reopen();
        }

        IEnumerator Reopen()
        {
            SceneManager.LoadScene("GuitarAR");
            yield return new WaitForSecondsRealtime(2f);
            _context = Object.FindAnyObjectByType<GuitarARApp>().Context;
            _prefab = _context.Modes.Available.Single(m => m.DisplayName == "Amp");
            _context.Modes.Start(_prefab);
            _mode = Object.FindAnyObjectByType<AmpMode>();
            _mode.Speaker.Detached = true;
            AudioListener.volume = 0;
            yield return null;
        }

        [TearDown]
        public void PutBack()
        {
            AmpInput.Override = null;
            Headphones.Override = null;
            AudioListener.volume = 1;
        }

        [UnityTest]
        public IEnumerator PlaysTheRiffAndTheKnobsChangeIt()
        {
            yield return Open();
            Press("Play");
            Assert.AreEqual(AmpSpeaker.Source.Phrase, _mode.Speaker.Now);
            Assert.AreEqual("Stop", Label("Play"));
            Assert.Greater(Loudest(_mode.Speaker, 3), 0.05f);

            Press("Lead");
            Assert.AreEqual(0.85f, _mode.Speaker.Settings.gain, 1e-4f);
            Assert.AreEqual(Speaker.Big, _mode.Speaker.Settings.speaker);
            Assert.AreEqual(0.5f, _mode.Speaker.Settings.volume, "a preset keeps the volume");
            Press("Small speaker");
            Assert.AreEqual(Speaker.Small, _mode.Speaker.Settings.speaker);

            AmpKnob volume = Knob("Volume");
            Press("More", volume.transform);
            Assert.AreEqual(0.55f, _mode.Speaker.Settings.volume, 1e-4f);
            for (int i = 0; i < 20; i++) Press("Less", volume.transform);
            Assert.AreEqual(0, _mode.Speaker.Settings.volume);
            Loudest(_mode.Speaker, 1);
            Assert.Less(Loudest(_mode.Speaker, 1), 1e-5f);

            Press("Play");
            Assert.AreEqual(AmpSpeaker.Source.Off, _mode.Speaker.Now);

            // Settings come back the next time.
            _context.Modes.Stop(_prefab);
            yield return Reopen();
            Assert.AreEqual(0.85f, _mode.Speaker.Settings.gain, 1e-4f);
            Assert.AreEqual(0, _mode.Speaker.Settings.volume);
        }

        /// <summary>Hears what leaves the amp, after Unity has placed it in the room.</summary>
        sealed class Ears : MonoBehaviour
        {
            public volatile float Left, Right;

            void OnAudioFilterRead(float[] data, int channels)
            {
                for (int i = 0; i + 1 < data.Length; i += channels)
                {
                    Left = Mathf.Max(Left, Mathf.Abs(data[i]));
                    Right = Mathf.Max(Right, Mathf.Abs(data[i + 1]));
                }
            }
        }

        [UnityTest]
        public IEnumerator TheSoundComesFromWhereTheAmpStands()
        {
            yield return Open();
            _mode.Speaker.Detached = false;
            // Nearly silent. At zero, Unity stops working out the sound at all.
            AudioListener.volume = 0.01f;
            Press("Play");
            Transform head = _context.Head;
            var ears = new Vector2[3];
            for (int i = 0; i < 3; i++)
            {
                // Left, right, and right but far away.
                _mode.Grab.transform.position = head.position + head.right * (i == 0 ? -2 : i == 1 ? 2 : 12);
                yield return new WaitForSecondsRealtime(0.3f);
                var heard = _mode.Speaker.gameObject.AddComponent<Ears>();
                yield return new WaitForSecondsRealtime(1.5f);
                ears[i] = new Vector2(heard.Left, heard.Right);
                Object.Destroy(heard);
            }
            Debug.Log($"AMP placed: left {ears[0]:F5}, right {ears[1]:F5}, far {ears[2]:F5}, buffer {AudioSettings.GetConfiguration().dspBufferSize}");
            if (ears[0] == Vector2.zero && ears[1] == Vector2.zero) Assert.Ignore("This computer plays no sound, so there is nothing to hear.");
            Assert.Greater(ears[0].x, ears[0].y * 1.5f);
            Assert.Greater(ears[1].y, ears[1].x * 1.5f);
            Assert.Less(ears[2].y, ears[1].y * 0.6f);
        }

        [UnityTest]
        public IEnumerator AKnobTurnsWhenItIsSlid()
        {
            yield return Open();
            AmpKnob gain = Knob("Gain");
            // Look straight at the knob, as a finger or a ray would.
            var probe = new GameObject("Probe").AddComponent<Camera>();
            probe.transform.position = gain.transform.position - gain.transform.forward * 0.4f;
            probe.transform.rotation = gain.transform.rotation;
            gain.GetComponentInParent<Canvas>().worldCamera = probe;
            yield return null;
            float before = gain.Value;
            Vector2 from = probe.WorldToScreenPoint(gain.transform.position), to = probe.WorldToScreenPoint(gain.transform.position + gain.transform.up * 0.065f);
            var e = new PointerEventData(EventSystem.current) { position = from, pressPosition = from };
            e.pointerPressRaycast = new RaycastResult { module = gain.GetComponentInParent<GraphicRaycaster>() };
            ExecuteEvents.Execute(gain.gameObject, e, ExecuteEvents.beginDragHandler);
            e.position = to;
            ExecuteEvents.Execute(gain.gameObject, e, ExecuteEvents.dragHandler);
            Assert.AreEqual(before + 0.5f, gain.Value, 0.03f, "6.5 cm is half the range");
            Assert.AreEqual(gain.Value, _mode.Speaker.Settings.gain);
            Object.Destroy(probe.gameObject);
        }

        [UnityTest]
        public IEnumerator RecordsAPhraseAndRepeatsIt()
        {
            AmpInput.Override = rate => new Player(rate);
            yield return Open();
            Press("Record");
            Assert.AreEqual(AmpSpeaker.Source.Recording, _mode.Speaker.Now);
            Assert.AreEqual("Finish", Label("Record"));
            float end = Time.realtimeSinceStartup + 12, loudest = 0;
            while (_mode.Speaker.Now == AmpSpeaker.Source.Recording && Time.realtimeSinceStartup < end)
            {
                // Stands in for the audio thread, which may not run without a sound card.
                loudest = Mathf.Max(loudest, Loudest(_mode.Speaker, 0.01f));
                yield return null;
            }
            Assert.AreEqual(AmpSpeaker.Source.Phrase, _mode.Speaker.Now, Status());
            StringAssert.Contains("Your phrase", Status());
            Assert.Less(loudest, 0.001f, "it must be silent while it records");
            Assert.IsTrue(Player.Closed, "the microphone must be given back");
            Assert.Greater(Loudest(_mode.Speaker, 1), 0.05f);
        }

        [UnityTest]
        public IEnumerator LiveNeedsHeadphones()
        {
            AmpInput.Override = rate => new Player(rate);
            yield return Open();
            Press("Live");
            Assert.AreEqual(AmpSpeaker.Source.Off, _mode.Speaker.Now);
            StringAssert.Contains("headphones", Status());

            Headphones.Override = () => Headphones.Kind.Wired;
            Press("Live");
            Assert.AreEqual(AmpSpeaker.Source.Live, _mode.Speaker.Now);
            Headphones.Override = () => Headphones.Kind.None;
            yield return new WaitForSecondsRealtime(1.2f);
            Assert.AreEqual(AmpSpeaker.Source.Off, _mode.Speaker.Now);
            StringAssert.Contains("unplugged", Status());
            Assert.IsTrue(Player.Closed);
        }

        [UnityTest]
        public IEnumerator StandsOnTheFloorAndStaysUprightWhenMoved()
        {
            yield return Open();
            Transform amp = _mode.Grab.transform;
            Assert.AreEqual(0, amp.position.y, 0.01f);
            Vector3 toHead = Vector3.ProjectOnPlane(_context.Head.position - amp.position, Vector3.up);
            Assert.Less(Vector3.Angle(-amp.forward, toHead), 1);

            var grabbable = amp.GetComponent<Grabbable>();
            Vector3 hand = amp.position + Vector3.up * 0.5f;
            grabbable.ProcessPointerEvent(new PointerEvent(7, PointerEventType.Hover, new Pose(hand, Quaternion.identity)));
            grabbable.ProcessPointerEvent(new PointerEvent(7, PointerEventType.Select, new Pose(hand, Quaternion.identity)));
            grabbable.ProcessPointerEvent(new PointerEvent(7, PointerEventType.Move, new Pose(hand + new Vector3(-1.5f, 0.3f, -0.2f), Quaternion.Euler(40, 10, 60))));
            yield return null;
            Assert.AreEqual(0.3f, amp.position.y, 0.02f);
            Assert.Less(Vector3.Angle(amp.up, Vector3.up), 0.1f);
            toHead = Vector3.ProjectOnPlane(_context.Head.position - amp.position, Vector3.up);
            Assert.Less(Vector3.Angle(-amp.forward, toHead), 2);
            grabbable.ProcessPointerEvent(new PointerEvent(7, PointerEventType.Unselect, new Pose(hand, Quaternion.identity)));
        }

        /// <summary>Runs the amp as the audio thread would, heard from right in front of it.</summary>
        static float Loudest(AmpSpeaker speaker, float seconds)
        {
            float loudest = 0;
            var data = new float[1024];
            for (int at = 0; at < seconds * speaker.SampleRate; at += 512)
            {
                Array.Fill(data, 1f);
                speaker.Fill(data, 2);
                loudest = Mathf.Max(loudest, data.Max(Mathf.Abs));
            }
            return loudest;
        }

        AmpKnob Knob(string name) => _mode.GetComponentsInChildren<AmpKnob>().Single(k => k.name == name);
        void Press(string button, Transform within = null) => (within != null ? within : _mode.transform).GetComponentsInChildren<Button>().First(b => b.name == button).onClick.Invoke();
        string Label(string button) => _mode.GetComponentsInChildren<Button>().First(b => b.name == button).GetComponentInChildren<TMP_Text>().text;
        string Status() => _mode.GetComponentsInChildren<TMP_Text>().Single(t => t.name == "Status").text;
    }
}
