using System;
using System.IO;
using System.Linq;
using GuitarAR.Listening;
using GuitarAR.Practice;
using GuitarAR.Songs;
using Oculus.Interaction.Editor.QuickActions;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace GuitarAR.Modes.Practice.EditorTools
{
    /// <summary>Generates the practice prefab, and pictures of it. Change this, not the prefab.</summary>
    public static class PracticeToolsBuilder
    {
        const string PrefabPath = "Assets/GuitarAR/Modes/Practice/Resources/GuitarARModes/Practice.prefab";
        const int Width = 1100, Height = 716, SettingsHeight = 284, MostStrings = 8;
        static readonly Color Back = new Color(0.07f, 0.08f, 0.11f, 0.94f), Control = new Color(0.20f, 0.22f, 0.28f);

        [MenuItem("Guitar AR/Modes/Build Practice prefab")]
        public static void Build()
        {
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            Directory.CreateDirectory(Path.GetDirectoryName(PrefabPath));
            AssetDatabase.Refresh();

            var root = new GameObject("Practice");
            var mode = root.AddComponent<PracticeToolsMode>();
            // 0.55 by 0.36 metres. Seen from 0.62 metres that is about 48 by 32 degrees.
            var canvas = new GameObject("Panel", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
            canvas.transform.SetParent(root.transform, false);
            canvas.GetComponent<Canvas>().renderMode = RenderMode.WorldSpace;
            canvas.GetComponent<CanvasScaler>().dynamicPixelsPerUnit = 2;
            var panel = canvas.GetComponent<RectTransform>();
            panel.sizeDelta = new Vector2(Width, Height);
            panel.localScale = Vector3.one * 0.0005f;

            // ---- Hidden while playing ----
            RectTransform settings = Box(panel, "Settings", 0, 0, Width, SettingsHeight);
            settings.gameObject.AddComponent<Image>().color = Back;
            TMP_Text title = MakeText(settings, "Title", 24, 16, 500, 76, 38, TextAlignmentOptions.Left);
            title.overflowMode = TextOverflowModes.Ellipsis;
            title.textWrappingMode = TextWrappingModes.NoWrap;
            Button part = MakeButton(settings, "Part", 540, 16, 236, 76);
            Button only = MakeButton(settings, "Click only", 786, 16, 290, 76);
            var from = MakeStepper(settings, "From", 24, 104);
            var to = MakeStepper(settings, "To", 405, 104);
            var speed = MakeStepper(settings, "Speed", 24, 192);
            Button loop = MakeButton(settings, "Loop", 786, 104, 290, 76);
            Button wait = MakeButton(settings, "Wait for me", 405, 192, 371, 76);
            Button click = MakeButton(settings, "Metronome", 786, 192, 290, 76);

            // ---- Always there ----
            RectTransform bottom = Box(panel, "Playing", 0, SettingsHeight + 8, Width, Height - SettingsHeight - 8);
            bottom.gameObject.AddComponent<Image>().color = Back;
            TMP_Text message = MakeText(bottom, "Message", 24, 10, 1052, 96, 34, TextAlignmentOptions.Left);
            message.enableAutoSizing = true;
            message.fontSizeMin = 24;
            message.fontSizeMax = 38;
            message.overflowMode = TextOverflowModes.Ellipsis;
            Button play = MakeButton(bottom, "Play", 886, 114, 190, 170);
            play.GetComponentInChildren<TMP_Text>().fontSize = 46;
            Button restart = MakeButton(bottom, "From the start", 886, 296, 190, 104);
            restart.GetComponentInChildren<TMP_Text>().textWrappingMode = TextWrappingModes.Normal;
            Button skip = MakeButton(bottom, "Skip note", 886, 296, 190, 104);
            TabStrip strip = MakeStrip(bottom);

            var so = new SerializedObject(mode);
            so.FindProperty("displayName").stringValue = "Practice";
            so.FindProperty("menuOrder").intValue = 250;
            so.FindProperty("exclusive").boolValue = false;
            foreach (var (name, stepper) in new[] { ("from", from), ("to", to), ("speed", speed) })
            {
                so.FindProperty(name + ".Less").objectReferenceValue = stepper.less;
                so.FindProperty(name + ".More").objectReferenceValue = stepper.more;
                so.FindProperty(name + ".Value").objectReferenceValue = stepper.value;
            }
            foreach (var (name, value) in new (string, Object)[]
                     {
                         ("settings", settings.gameObject), ("loop", loop), ("wait", wait), ("click", click), ("part", part), ("metronomeOnly", only),
                         ("play", play), ("restart", restart), ("skip", skip), ("title", title), ("message", message), ("strip", strip)
                     }) so.FindProperty(name).objectReferenceValue = value;
            so.ApplyModifiedPropertiesWithoutUndo();

            // The app's scene already has the module that passes touches to canvases.
            QuickActionsAPI.AddPokeCanvasInteraction(canvas, false);
            QuickActionsAPI.AddRayCanvasInteraction(canvas, false);
            PrefabUtility.SaveAsPrefabAsset(root, PrefabPath);
            Object.DestroyImmediate(root);
            Debug.Log("GUITAR_AR_PRACTICE_PREFAB_OK");
        }

        static TabStrip MakeStrip(RectTransform bottom)
        {
            RectTransform window = Box(bottom, "Tab", 24, 114, 846, 286);
            window.gameObject.AddComponent<Image>().color = new Color(0.12f, 0.13f, 0.17f);
            var lines = new Object[MostStrings];
            for (int i = 0; i < MostStrings; i++)
            {
                RectTransform line = Box(window, "String " + (i + 1), 0, 0, 846, 3);
                line.pivot = new Vector2(0, 0.5f);
                Plain(line, new Color(0.45f, 0.48f, 0.55f));
                lines[i] = line;
            }
            RectTransform playhead = Box(window, "Now", 110, 0, 6, 286);
            playhead.pivot = new Vector2(0.5f, 1);
            Plain(playhead, new Color(1f, 0.82f, 0.25f));

            // A canvas of its own can slide without everything on it being built again.
            RectTransform content = Box(window, "Notes", 0, 0, 846, 286);
            content.gameObject.AddComponent<Canvas>();
            RectTransform bar = Box(content, "Bar line", 0, 0, 3, 286);
            Image barLine = Plain(bar, Color.white);
            RectTransform note = Box(content, "Note", 0, 0, 44, 40);
            note.pivot = Vector2.one * 0.5f;
            Image noteImage = Plain(note, Color.blue);
            TMP_Text fret = MakeText(note, "Fret", 0, 0, 44, 40, 34, TextAlignmentOptions.Center);
            fret.textWrappingMode = TextWrappingModes.NoWrap;
            fret.enableAutoSizing = true;
            fret.fontSizeMin = 18;
            fret.fontSizeMax = 34;
            fret.fontStyle = FontStyles.Bold;
            bar.gameObject.SetActive(false);
            note.gameObject.SetActive(false);

            var strip = window.gameObject.AddComponent<TabStrip>();
            var so = new SerializedObject(strip);
            so.FindProperty("window").objectReferenceValue = window;
            so.FindProperty("content").objectReferenceValue = content;
            so.FindProperty("note").objectReferenceValue = noteImage;
            so.FindProperty("barLine").objectReferenceValue = barLine;
            so.FindProperty("playhead").objectReferenceValue = playhead;
            SerializedProperty strings = so.FindProperty("strings");
            strings.arraySize = MostStrings;
            for (int i = 0; i < MostStrings; i++) strings.GetArrayElementAtIndex(i).objectReferenceValue = lines[i];
            so.ApplyModifiedPropertiesWithoutUndo();
            return strip;
        }

        static Image Plain(RectTransform rect, Color colour)
        {
            var image = rect.gameObject.AddComponent<Image>();
            image.color = colour;
            image.raycastTarget = false;
            return image;
        }

        static (Button less, Button more, TMP_Text value) MakeStepper(Transform parent, string name, float x, float y)
        {
            Button less = MakeButton(parent, name + " less", x, y, 84, 76), more = MakeButton(parent, name + " more", x + 287, y, 84, 76);
            less.GetComponentInChildren<TMP_Text>().text = "-";
            more.GetComponentInChildren<TMP_Text>().text = "+";
            foreach (Button button in new[] { less, more })
            {
                button.GetComponentInChildren<TMP_Text>().fontSize = 48;
                button.gameObject.AddComponent<HoldButton>();
            }
            TMP_Text value = MakeText(parent, name, x + 88, y, 195, 76, 30, TextAlignmentOptions.Center);
            value.enableAutoSizing = true;
            value.fontSizeMin = 20;
            value.fontSizeMax = 32;
            return (less, more, value);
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

        static Button MakeButton(Transform parent, string label, float x, float y, float width, float height)
        {
            RectTransform rect = Box(parent, label, x, y, width, height);
            var image = rect.gameObject.AddComponent<Image>();
            image.color = Control;
            var button = rect.gameObject.AddComponent<Button>();
            button.targetGraphic = image;
            TMP_Text text = MakeText(rect, "Label", 10, 6, width - 20, height - 12, 32, TextAlignmentOptions.Center);
            text.text = label;
            text.textWrappingMode = TextWrappingModes.NoWrap;
            text.overflowMode = TextOverflowModes.Ellipsis;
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

        /// <summary>Command line entry point.</summary>
        public static void BuildFromCommandLine() => Build();
    }
}
