using System.Collections;
using System.Linq;
using GuitarAR.App;
using GuitarAR.Hands;
using NUnit.Framework;
using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UI;

namespace GuitarAR.Modes.Chords.Tests
{
    /// <summary>Runs in the real scene. Any error that is logged fails the test.</summary>
    public class ChordLibraryModeTests
    {
        const string LeftHandedKey = "GuitarAR.Chords.LeftHanded";

        [UnityTest]
        public IEnumerator PickingAChordMakesTheGiantHandFormIt()
        {
            bool hadKey = PlayerPrefs.HasKey(LeftHandedKey);
            int had = PlayerPrefs.GetInt(LeftHandedKey);
            PlayerPrefs.DeleteKey(LeftHandedKey);
            SceneManager.LoadScene("GuitarAR");
            yield return new WaitForSecondsRealtime(2f);

            PracticeContext context = Object.FindAnyObjectByType<GuitarARApp>().Context;
            context.Hands.Source = new DemoHands();
            GiantHandStage stage = GiantHandStage.Current;
            float end = Time.realtimeSinceStartup + 8f;
            while (!stage.IsPlaced && Time.realtimeSinceStartup < end) yield return null;
            Assert.IsTrue(stage.IsPlaced);

            PracticeMode prefab = context.Modes.Available.Single(m => m.DisplayName == "Chord library");
            context.Modes.Start(prefab);
            var mode = Object.FindAnyObjectByType<ChordLibraryMode>();
            Press(mode, "G");
            Press(mode, "Seventh");
            Assert.AreEqual("G7", mode.Chosen.Name);
            StringAssert.Contains("G  B  D  F", Text(mode, "Details"));
            CollectionAssert.AreEqual(mode.Voicing.Notes, context.Neck.Notes, "the fret overlay should show the same notes");

            yield return new WaitForSecondsRealtime(1.5f);
            Assert.AreEqual(1f, Giant("Giant Chord Hand").Visibility);
            Assert.AreEqual(0f, Giant("Giant Left Hand").Visibility, "the player's own giant hands make way");
            foreach (Renderer part in mode.Display.GetComponentsInChildren<Renderer>())
                Assert.Less(HalfAngle(stage, part.bounds), 27f, part.name + " should fit the view of VR Glasses");

            string first = Text(mode, "Fingering");
            Press(mode, "Next shape");
            Assert.AreNotEqual(first, Text(mode, "Fingering"));

            Press(mode, "Show my hands");
            yield return new WaitForSecondsRealtime(1f);
            Assert.AreEqual(1f, Giant("Giant Left Hand").Visibility);
            Assert.IsFalse(mode.Display.gameObject.activeSelf);

            Press(mode, "A");
            Assert.IsFalse(context.Neck.Shape.LeftHanded);
            Press(mode, "Right-handed");
            Assert.IsTrue(context.Neck.Shape.LeftHanded);
            yield return new WaitForSecondsRealtime(1f);
            Assert.AreEqual(Side.Right, mode.Display.Hand.Side);

            context.Modes.Stop(prefab);
            yield return new WaitForSecondsRealtime(1f);
            Assert.IsNull(context.Neck.Notes);
            Assert.AreEqual(1f, Giant("Giant Left Hand").Visibility, "the player's hands come back");

            if (hadKey) PlayerPrefs.SetInt(LeftHandedKey, had);
            else PlayerPrefs.DeleteKey(LeftHandedKey);
        }

        /// <summary>The largest angle between straight ahead and a corner, seen from where the stage was set up.</summary>
        static float HalfAngle(GiantHandStage stage, Bounds bounds)
        {
            Vector3 ahead = stage.Pose.rotation * Vector3.forward, eye = stage.Pose.position - ahead * stage.Distance;
            float most = 0f;
            for (int i = 0; i < 8; i++)
            {
                Vector3 corner = bounds.center + Vector3.Scale(bounds.extents, new Vector3((i & 1) * 2 - 1, (i & 2) - 1, (i & 4) / 2 - 1));
                Vector3 local = Quaternion.Inverse(stage.Pose.rotation) * (corner - eye);
                most = Mathf.Max(most, Mathf.Atan2(Mathf.Abs(local.x), local.z) * Mathf.Rad2Deg, Mathf.Atan2(Mathf.Abs(local.y), local.z) * Mathf.Rad2Deg);
            }
            return most;
        }

        static GiantHand Giant(string name) => Object.FindObjectsByType<GiantHand>(FindObjectsInactive.Include).Single(g => g.name == name);
        static void Press(ChordLibraryMode mode, string button) => mode.GetComponentsInChildren<Button>().Single(b => b.name == button).onClick.Invoke();
        static string Text(ChordLibraryMode mode, string name) => mode.GetComponentsInChildren<TMP_Text>().Single(t => t.name == name).text;
    }
}
