using System.Collections;
using System.Linq;
using GuitarAR.App;
using GuitarAR.Hands;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UI;

namespace GuitarAR.Tests
{
    /// <summary>
    /// Runs the real scene. With no headset it uses demo hands. Any error or exception that is
    /// logged, including the Interaction SDK's wiring checks, fails the test.
    /// </summary>
    public class SceneTests
    {
        [UnityTest]
        public IEnumerator HandsAreMirroredAndTheMenuWorks()
        {
            SceneManager.LoadScene("GuitarAR");
            yield return new WaitForSecondsRealtime(3f);

            var app = Object.FindAnyObjectByType<GuitarARApp>();
            app.Context.Hands.Source = new DemoHands();
            yield return new WaitForSecondsRealtime(2f);

            var stage = Object.FindAnyObjectByType<GiantHandStage>();
            Assert.IsTrue(stage.IsPlaced, "stage should set itself up once both hands are visible");
            GiantHand[] giants = Object.FindObjectsByType<GiantHand>(FindObjectsInactive.Exclude);
            Assert.AreEqual(2, giants.Length);
            Assert.IsTrue(giants.All(g => g.Visibility == 1f));

            Button check = Object.FindObjectsByType<Button>(FindObjectsInactive.Exclude).Single(b => b.name == "Tracking check");
            PracticeMode mode = app.Context.Modes.Available.Single(m => m.DisplayName == "Tracking check");
            check.onClick.Invoke();
            Assert.IsTrue(app.Context.Modes.IsRunning(mode));
            yield return new WaitForSecondsRealtime(1f);
            check.onClick.Invoke();
            Assert.IsFalse(app.Context.Modes.IsRunning(mode));
        }
    }
}
