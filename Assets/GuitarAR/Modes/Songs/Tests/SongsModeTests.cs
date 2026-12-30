using System.Collections;
using System.Linq;
using GuitarAR.App;
using GuitarAR.Songs;
using NUnit.Framework;
using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UI;

namespace GuitarAR.Modes.Songs.Tests
{
    /// <summary>Runs in the real scene. Any error that is logged fails the test.</summary>
    public class SongsModeTests
    {
        [UnityTest]
        public IEnumerator ChoosingASongMakesItCurrent()
        {
            SceneManager.LoadScene("GuitarAR");
            yield return new WaitForSecondsRealtime(2f);
            SongLibrary.SetCurrent(null);

            ModeHost modes = Object.FindAnyObjectByType<GuitarARApp>().Context.Modes;
            PracticeMode prefab = modes.Available.Single(m => m.DisplayName == "Songs");
            modes.Start(prefab);
            var mode = Object.FindAnyObjectByType<SongsMode>();
            yield return null;

            int changes = 0;
            SongLibrary.CurrentChanged += () => changes++;
            Press(mode, "Song 2");
            yield return WaitForSong("Ode to Joy");
            Assert.AreEqual(1, changes);
            Assert.AreEqual(3, SongLibrary.Current.Parts.Count);
            StringAssert.Contains("Beethoven", Text(mode, "Details"));

            Press(mode, "Next");
            Assert.AreEqual("2 of 2", Text(mode, "Page"));
            Press(mode, "Song 5");
            yield return WaitForSong("Für Elise (theme)");

            Press(mode, "Exercises");
            Assert.AreEqual("1 of 2", Text(mode, "Page"));
            // Two quick presses: the last one counts.
            Press(mode, "Song 1");
            Press(mode, "Song 5");
            yield return WaitForSong("C major scale");
            yield return new WaitForSecondsRealtime(0.5f);
            Assert.AreEqual("C major scale", SongLibrary.Current.Title);
            StringAssert.Contains("C major scale", Text(mode, "Details"));

            Press(mode, "My files");
            modes.Stop(prefab);
            Assert.AreEqual("C major scale", SongLibrary.Current.Title, "the song stays chosen when the list is closed");
        }

        static void Press(SongsMode mode, string button) => mode.GetComponentsInChildren<Button>().Single(b => b.name == button).onClick.Invoke();

        static string Text(SongsMode mode, string name) => mode.GetComponentsInChildren<TMP_Text>().Single(t => t.name == name).text;

        static IEnumerator WaitForSong(string title)
        {
            float end = Time.realtimeSinceStartup + 10f;
            while (SongLibrary.Current?.Title != title && Time.realtimeSinceStartup < end) yield return null;
            yield return null;
            Assert.AreEqual(title, SongLibrary.Current?.Title);
        }
    }
}
