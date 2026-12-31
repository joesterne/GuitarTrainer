using System.IO;
using System.Linq;
using GuitarAR.Hands;
using GuitarAR.Takes;
using Oculus.Interaction.Editor.QuickActions;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace GuitarAR.Modes.Recording.EditorTools
{
    /// <summary>Generates the Recording prefab and pictures of it. Change this, not the prefab.</summary>
    public static class RecordingBuilder
    {
        const string PrefabPath = "Assets/GuitarAR/Modes/Recording/Resources/GuitarARModes/Recording.prefab";
        const int Rows = 5;

        [MenuItem("Guitar AR/Modes/Build Recording prefab")]
        public static void Build()
        {
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            Directory.CreateDirectory(Path.GetDirectoryName(PrefabPath));
            AssetDatabase.Refresh();

            var root = new GameObject("Recording");
            var mode = root.AddComponent<RecordingMode>();

            // ---- The panel within reach: 0.5 by 0.34 metres, like the Songs panel. ----
            RectTransform panel = MakeCanvas(root.transform, "Panel", 1000, 680, 0.0005f);
            panel.gameObject.AddComponent<GraphicRaycaster>();
            Box(panel, "Background", 0, 0, 1000, 680).gameObject.AddComponent<Image>().color = new Color(0.07f, 0.08f, 0.11f, 0.94f);
            Button[] rows = Enumerable.Range(1, Rows)
                .Select(i => MakeButton(panel, "Take " + i, 24, 24 + (i - 1) * 92, 520, 80, TextAlignmentOptions.Left)).ToArray();
            Button previous = MakeButton(panel, "Previous", 24, 488, 160, 76), next = MakeButton(panel, "Next", 384, 488, 160, 76);
            TMP_Text page = MakeText(panel, "Page", 190, 488, 188, 76, 30, TextAlignmentOptions.Center);

            Button record = MakeButton(panel, "Record", 568, 24, 408, 100);
            Button play = MakeButton(panel, "Play", 568, 136, 198, 80), stop = MakeButton(panel, "Stop", 778, 136, 198, 80);
            Button back = MakeButton(panel, "Back 5 s", 568, 228, 198, 76), forward = MakeButton(panel, "Skip 5 s", 778, 228, 198, 76);
            Button earlier = MakeButton(panel, "Hands earlier", 568, 316, 198, 76), later = MakeButton(panel, "Hands later", 778, 316, 198, 76);
            foreach (Button b in new[] { earlier, later }) b.GetComponentInChildren<TMP_Text>().fontSize = 27;
            Button delete = MakeButton(panel, "Delete", 568, 404, 408, 72);

            RectTransform bar = Box(panel, "Bar", 568, 492, 408, 14);
            bar.gameObject.AddComponent<Image>().color = new Color(0.20f, 0.22f, 0.28f);
            var progress = new GameObject("Progress", typeof(RectTransform)).GetComponent<RectTransform>();
            progress.SetParent(bar, false);
            progress.anchorMin = Vector2.zero;
            progress.anchorMax = new Vector2(0, 1);
            progress.offsetMin = progress.offsetMax = Vector2.zero;
            progress.gameObject.AddComponent<Image>().color = new Color(1f, 0.82f, 0.45f);
            TMP_Text time = MakeText(panel, "Time", 568, 512, 408, 48, 30, TextAlignmentOptions.Center);
            TMP_Text status = MakeText(panel, "Status", 28, 574, 944, 98, 32, TextAlignmentOptions.Center);
            status.enableAutoSizing = true;
            status.fontSizeMin = 26;
            status.fontSizeMax = 34;
            QuickActionsAPI.AddPokeCanvasInteraction(panel.gameObject, false);
            QuickActionsAPI.AddRayCanvasInteraction(panel.gameObject, false);

            // ---- A line of text across the room, so that the player needn't look at the panel. ----
            RectTransform banner = MakeCanvas(root.transform, "Banner", 900, 120, 0.0014f);
            Box(banner, "Background", 0, 0, 900, 120).gameObject.AddComponent<Image>().color = new Color(0.07f, 0.08f, 0.11f, 0.8f);
            TMP_Text bannerText = MakeText(banner, "Text", 20, 8, 860, 104, 62, TextAlignmentOptions.Center);
            banner.gameObject.SetActive(false);

            // Heard the same in both ears, as the player heard their own guitar.
            var sound = new GameObject("Sound", typeof(AudioSource));
            sound.transform.SetParent(root.transform, false);
            var source = sound.GetComponent<AudioSource>();
            source.playOnAwake = false;
            source.spatialBlend = 0;
            source.priority = 0;
            var player = sound.AddComponent<TakePlayer>();
            var ticks = new GameObject("Ticks", typeof(AudioSource));
            ticks.transform.SetParent(root.transform, false);
            ticks.GetComponent<AudioSource>().playOnAwake = false;

            var so = new SerializedObject(mode);
            so.FindProperty("displayName").stringValue = "Recording";
            so.FindProperty("menuOrder").intValue = 400;
            so.FindProperty("exclusive").boolValue = false;
            SerializedProperty list = so.FindProperty("rows");
            list.arraySize = rows.Length;
            for (int i = 0; i < rows.Length; i++) list.GetArrayElementAtIndex(i).objectReferenceValue = rows[i];
            foreach (var (field, value) in new (string, Object)[]
                     {
                         ("panel", panel), ("banner", banner), ("bannerText", bannerText), ("status", status), ("page", page), ("time", time),
                         ("player", player), ("ticks", ticks.GetComponent<AudioSource>()), ("previous", previous), ("next", next),
                         ("record", record), ("play", play), ("stop", stop), ("back", back), ("forward", forward),
                         ("earlier", earlier), ("later", later), ("delete", delete), ("progress", progress)
                     })
                so.FindProperty(field).objectReferenceValue = value;
            so.ApplyModifiedPropertiesWithoutUndo();

            PrefabUtility.SaveAsPrefabAsset(root, PrefabPath);
            Object.DestroyImmediate(root);
            Debug.Log("GUITAR_AR_RECORDING_PREFAB_OK");
        }

        static RectTransform MakeCanvas(Transform parent, string name, float width, float height, float pixel)
        {
            var canvas = new GameObject(name, typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler));
            canvas.transform.SetParent(parent, false);
            canvas.GetComponent<Canvas>().renderMode = RenderMode.WorldSpace;
            canvas.GetComponent<CanvasScaler>().dynamicPixelsPerUnit = 2;
            var rect = canvas.GetComponent<RectTransform>();
            rect.sizeDelta = new Vector2(width, height);
            rect.localScale = Vector3.one * pixel;
            return rect;
        }

        /// <summary>Placed in pixels from the top left corner.</summary>
        static RectTransform Box(Transform parent, string name, float x, float y, float width, float height)
        {
            var rect = new GameObject(name, typeof(RectTransform)).GetComponent<RectTransform>();
            rect.SetParent(parent, false);
            rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(0, 1);
            rect.anchoredPosition = new Vector2(x, -y);
            rect.sizeDelta = new Vector2(width, height);
            return rect;
        }

        static Button MakeButton(Transform parent, string label, float x, float y, float width, float height,
            TextAlignmentOptions alignment = TextAlignmentOptions.Center)
        {
            RectTransform rect = Box(parent, label, x, y, width, height);
            var image = rect.gameObject.AddComponent<Image>();
            image.color = new Color(0.20f, 0.22f, 0.28f);
            var button = rect.gameObject.AddComponent<Button>();
            button.targetGraphic = image;
            TMP_Text text = MakeText(rect, "Label", 14, 6, width - 28, height - 12, 32, alignment);
            text.text = label;
            text.textWrappingMode = TextWrappingModes.NoWrap;
            return button;
        }

        static TMP_Text MakeText(Transform parent, string name, float x, float y, float width, float height, float size, TextAlignmentOptions alignment)
        {
            var text = Box(parent, name, x, y, width, height).gameObject.AddComponent<TextMeshProUGUI>();
            text.fontSize = size;
            text.alignment = alignment;
            text.raycastTarget = false;
            return text;
        }

        // ---- Pictures ----

        /// <summary>Command line entry point.</summary>
        public static void BuildAndPreview()
        {
            Build();
            Render();
        }

        [MenuItem("Guitar AR/Modes/Render Recording previews")]
        public static void Render()
        {
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            Directory.CreateDirectory("Builds/Previews");
            var root = Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath));
            TMP_Text Text(string name) => root.GetComponentsInChildren<TMP_Text>(true).Single(t => t.name == name);
            Transform panel = root.transform.Find("Panel"), banner = root.transform.Find("Banner");
            string[] names = { "31 Dec, 15:04", "31 Dec, 14:51", "30 Dec, 20:17" }, lengths = { "1:23", "0:48", "3:06" };
            for (int i = 0; i < Rows; i++)
            {
                Transform row = panel.Find("Take " + (i + 1));
                row.gameObject.SetActive(i < names.Length);
                if (i >= names.Length) continue;
                row.GetComponentInChildren<TMP_Text>().text = $"{names[i]}<pos=78%>{lengths[i]}";
                if (i == 0) row.GetComponent<Image>().color = new Color(0.16f, 0.50f, 0.38f);
            }
            Text("Page").text = "1 of 1";
            Text("Time").text = "0:31 of 1:23";
            Text("Status").text = "The giant hands show the take, not your own hands.";
            panel.Find("Play").GetComponent<Image>().color = new Color(0.16f, 0.50f, 0.38f);
            panel.Find("Play").GetComponentInChildren<TMP_Text>().text = "Pause";
            ((RectTransform)panel.Find("Bar/Progress")).anchorMax = new Vector2(31f / 83f, 1);
            banner.gameObject.SetActive(true);
            banner.GetComponentInChildren<TMP_Text>().text = "Replay  0:31";

            var head = new Vector3(0, 1.5f, 0);
            panel.position = head + new Vector3(0.47f, -0.18f, 0.40f);
            panel.rotation = Quaternion.LookRotation(panel.position - head);
            banner.position = head + new Vector3(0f, 0.84f, 2.4f);
            banner.rotation = Quaternion.LookRotation(banner.position - head);

            var material = AssetDatabase.LoadAssetAtPath<Material>("Assets/GuitarAR/Hands/GiantHand.mat");
            var source = new DemoHands(null, () => 2.0);
            HandFrame left = new HandFrame(Side.Left), right = new HandFrame(Side.Right);
            source.Read(left);
            source.Read(right);
            Vector3 middle = (left[HandJoint.Palm].position + right[HandJoint.Palm].position) * 0.5f;
            var mapping = new GiantHandMapping(new Pose(middle, Quaternion.identity), new Pose(new Vector3(0f, 1.4f, 3f), Quaternion.identity), 6f, GiantHandView.Mirror);
            GiantHand.Create("L", null, material).Show(left, mapping, 1f);
            GiantHand.Create("R", null, material).Show(right, mapping, 1f);

            var camera = new GameObject("Eye").AddComponent<Camera>();
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = new Color(0.45f, 0.42f, 0.38f);
            camera.nearClipPlane = 0.05f;
            camera.transform.position = head;
            // The field of view of the glasses, straight ahead and then half way to the panel.
            camera.fieldOfView = 66;
            Save(camera, 1050, 990, "recording-ahead");
            camera.transform.rotation = Quaternion.Euler(4, 20, 0);
            Save(camera, 1050, 990, "recording");
            camera.transform.rotation = panel.rotation;
            camera.fieldOfView = 34;
            Save(camera, 1500, 1050, "recording-panel");
            Debug.Log("GUITAR_AR_RECORDING_PREVIEW_OK");
        }

        static void Save(Camera camera, int width, int height, string name)
        {
            var target = new RenderTexture(width, height, 24) { antiAliasing = 4 };
            camera.targetTexture = target;
            Canvas.ForceUpdateCanvases();
            camera.Render();
            RenderTexture.active = target;
            var image = new Texture2D(width, height, TextureFormat.RGB24, false);
            image.ReadPixels(new Rect(0, 0, width, height), 0, 0);
            image.Apply();
            File.WriteAllBytes($"Builds/Previews/{name}.png", image.EncodeToPNG());
            RenderTexture.active = null;
            camera.targetTexture = null;
        }
    }
}
