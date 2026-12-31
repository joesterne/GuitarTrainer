using System;
using System.IO;
using GuitarAR.Listening;
using Oculus.Interaction.Editor.QuickActions;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace GuitarAR.Modes.Tuner.EditorTools
{
    /// <summary>Generates the tuner's prefab and a picture of it. Change this, not the prefab.</summary>
    public static class TunerBuilder
    {
        const string PrefabPath = "Assets/GuitarAR/Modes/Tuner/Resources/GuitarARModes/Tuner.prefab";
        const float Pixel = 0.00045f, Width = 1000f, Height = 760f;
        static readonly Color Dim = new Color(0.62f, 0.65f, 0.72f), Track = new Color(0.12f, 0.13f, 0.17f);
        static readonly Color GoodZone = new Color(0.16f, 0.50f, 0.38f);

        [MenuItem("Guitar AR/Modes/Build Tuner prefab")]
        public static void Build()
        {
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            Directory.CreateDirectory(Path.GetDirectoryName(PrefabPath));
            AssetDatabase.Refresh();

            var root = new GameObject("Tuner");
            var mode = root.AddComponent<TunerMode>();
            var canvas = new GameObject("Panel", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
            canvas.transform.SetParent(root.transform, false);
            canvas.GetComponent<Canvas>().renderMode = RenderMode.WorldSpace;
            canvas.GetComponent<CanvasScaler>().dynamicPixelsPerUnit = 2;
            var panel = canvas.GetComponent<RectTransform>();
            panel.sizeDelta = new Vector2(Width, Height);
            panel.localScale = Vector3.one * Pixel;
            MakeImage(panel, "Background", 0, 0, Width, Height, new Color(0.07f, 0.08f, 0.11f, 0.94f), true);

            Button previous = MakeButton(panel, "<", 24, 22, 84, 76), next = MakeButton(panel, ">", 548, 22, 84, 76);
            TMP_Text tuning = MakeText(panel, "Tuning", 116, 22, 424, 76, 40, TextAlignmentOptions.Center);
            Button automatic = MakeButton(panel, "Find string", 652, 22, 324, 76);

            TMP_Text name = MakeText(panel, "String", 24, 122, 290, 120, 40, TextAlignmentOptions.Right);
            TMP_Text note = MakeText(panel, "Note", 330, 106, 340, 150, 150, TextAlignmentOptions.Center);
            TMP_Text offset = MakeText(panel, "Offset", 686, 122, 290, 120, 56, TextAlignmentOptions.Left);
            note.fontStyle = FontStyles.Bold;

            // From -50 to +50 cents. The green part is what counts as in tune.
            const float meterWidth = 952, travel = 460;
            RectTransform meter = MakeImage(panel, "Meter", 24, 270, meterWidth, 72, Track).rectTransform;
            float zone = StringTuner.InTuneCents / 50f * travel;
            Centre(MakeImage(meter, "In tune", 0, 0, zone * 2f, 72, GoodZone).rectTransform, 0f);
            foreach (int cents in new[] { -50, -40, -30, -20, -10, 10, 20, 30, 40, 50 })
                Centre(MakeImage(meter, "Mark", 0, 0, 3, 26, Dim).rectTransform, cents / 50f * travel);
            Image needle = MakeImage(meter, "Needle", 0, 0, 14, 92, Color.white);
            Centre(needle.rectTransform, 0f);
            MakeText(panel, "Low", 24, 344, 300, 40, 30, TextAlignmentOptions.Left).text = "Too low";
            MakeText(panel, "High", 676, 344, 300, 40, 30, TextAlignmentOptions.Right).text = "Too high";

            TMP_Text status = MakeText(panel, "Status", 24, 384, 952, 84, 36, TextAlignmentOptions.Center);
            status.enableAutoSizing = true;
            status.fontSizeMin = 28;
            status.fontSizeMax = 38;

            var strings = new TunerString[6];
            for (int i = 0; i < 6; i++) strings[i] = MakeString(panel, 6 - i, 24 + i * 160.4f, 480);

            QuickActionsAPI.AddPokeCanvasInteraction(canvas, false);
            QuickActionsAPI.AddRayCanvasInteraction(canvas, false);

            Assign(mode, ("tuningName", tuning), ("stringName", name), ("note", note), ("offset", offset), ("status", status),
                ("previous", previous), ("next", next), ("automatic", automatic), ("needle", needle.rectTransform), ("needleImage", needle));
            var so = new SerializedObject(mode);
            so.FindProperty("displayName").stringValue = "Tuner";
            so.FindProperty("menuOrder").intValue = 100;
            so.FindProperty("exclusive").boolValue = false;
            so.FindProperty("needleTravel").floatValue = travel;
            SerializedProperty list = so.FindProperty("strings");
            list.arraySize = strings.Length;
            for (int i = 0; i < strings.Length; i++) list.GetArrayElementAtIndex(i).objectReferenceValue = strings[i];
            so.ApplyModifiedPropertiesWithoutUndo();

            PrefabUtility.SaveAsPrefabAsset(root, PrefabPath);
            AssetDatabase.SaveAssets();
            Object.DestroyImmediate(root);
            Debug.Log("GUITAR_AR_TUNER_PREFAB_OK");
        }

        static TunerString MakeString(Transform parent, int number, float x, float y)
        {
            const float width = 150, height = 256, trackTop = 66, trackHeight = 132;
            Image background = MakeImage(parent, $"String {number}", x, y, width, height, Track, true);
            Transform all = background.transform;
            var button = background.gameObject.AddComponent<Button>();
            button.targetGraphic = background;
            button.transition = Selectable.Transition.None;
            TMP_Text note = MakeText(all, "Note", 44, 4, 100, 60, 50, TextAlignmentOptions.Center);
            note.fontStyle = FontStyles.Bold;
            TMP_Text label = MakeText(all, "Number", 8, 8, 40, 50, 28, TextAlignmentOptions.Center);
            label.text = number.ToString();
            label.color = Dim;
            // The string itself, with a line across it where its note is.
            Image track = MakeImage(all, "Track", width / 2 - 3, trackTop, 6, trackHeight, Dim);
            MakeImage(all, "Middle", 20, trackTop + trackHeight / 2 - 2, width - 40, 4, GoodZone);
            Image marker = MakeImage(track.transform, "Marker", 0, 0, 84, 16, Color.white);
            Centre(marker.rectTransform, 0f);
            TMP_Text offset = MakeText(all, "Offset", 2, 202, width - 4, 50, 32, TextAlignmentOptions.Center);

            var view = background.gameObject.AddComponent<TunerString>();
            Assign(view, ("button", button), ("background", background), ("marker", marker), ("note", note), ("number", offset));
            var so = new SerializedObject(view);
            so.FindProperty("travel").floatValue = trackHeight / 2 - 8;
            so.ApplyModifiedPropertiesWithoutUndo();
            return view;
        }

        static void Centre(RectTransform rect, float x)
        {
            rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(0.5f, 0.5f);
            rect.anchoredPosition = new Vector2(x, 0f);
        }

        static RectTransform Place(Transform parent, string name, float x, float y, float width, float height)
        {
            var rect = new GameObject(name, typeof(RectTransform)).GetComponent<RectTransform>();
            rect.SetParent(parent, false);
            rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(0, 1);
            rect.anchoredPosition = new Vector2(x, -y);
            rect.sizeDelta = new Vector2(width, height);
            return rect;
        }

        static Image MakeImage(Transform parent, string name, float x, float y, float width, float height, Color colour, bool touchable = false)
        {
            var image = Place(parent, name, x, y, width, height).gameObject.AddComponent<Image>();
            image.color = colour;
            image.raycastTarget = touchable;
            return image;
        }

        static Button MakeButton(Transform parent, string label, float x, float y, float width, float height)
        {
            Image image = MakeImage(parent, label, x, y, width, height, new Color(0.20f, 0.22f, 0.28f), true);
            var button = image.gameObject.AddComponent<Button>();
            button.targetGraphic = image;
            MakeText(image.transform, "Label", 6, 6, width - 12, height - 12, 36, TextAlignmentOptions.Center).text = label;
            return button;
        }

        static TMP_Text MakeText(Transform parent, string name, float x, float y, float width, float height, float size, TextAlignmentOptions alignment)
        {
            var text = Place(parent, name, x, y, width, height).gameObject.AddComponent<TextMeshProUGUI>();
            text.fontSize = size;
            text.alignment = alignment;
            text.raycastTarget = false;
            return text;
        }

        static void Assign(Object target, params (string field, Object value)[] values)
        {
            var so = new SerializedObject(target);
            foreach (var (field, value) in values)
            {
                if (value == null) throw new InvalidOperationException($"{target.GetType().Name}.{field} has nothing to refer to");
                so.FindProperty(field).objectReferenceValue = value;
            }
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        /// <summary>Command line entry point.</summary>
        public static void BuildAndPreview()
        {
            Build();
            Render();
        }

        /// <summary>The tuner as the player sees it, in the field of view of the glasses, halfway through tuning.</summary>
        static void Render()
        {
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            Directory.CreateDirectory("Builds/Previews");
            var root = Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath));
            root.transform.position = new Vector3(0f, -0.04f, 0.6f);
            root.transform.rotation = Quaternion.LookRotation(root.transform.position);
            var mode = root.GetComponent<TunerMode>();
            var tuner = new StringTuner(Tuning.All[0]);
            float[] cents = { 1f, -1f, 2f, -18f };
            double time = 0.0;
            for (int i = 0; i < cents.Length; i++, time += 1.0)
                for (int k = 0; k < 60; k++, time += 0.01)
                    tuner.Hear(new PitchReading(time, new PitchEstimate((float)Pitch.ToFrequency(tuner.Tuning.Midi(6 - i) + cents[i] / 100.0), 1f), -30f));
            mode.Preview(tuner);

            var camera = new GameObject("Eye").AddComponent<Camera>();
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = new Color(0.45f, 0.42f, 0.38f);
            camera.nearClipPlane = 0.05f;
            camera.fieldOfView = 66;
            Save(camera, 1400, 1320, "tuner-in-glasses");
            camera.transform.rotation = root.transform.rotation;
            camera.fieldOfView = 34;
            Save(camera, 1400, 1080, "tuner");
            Debug.Log("GUITAR_AR_TUNER_PREVIEW_OK");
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
