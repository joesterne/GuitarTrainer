using System.IO;
using System.Linq;
using Oculus.Interaction.Editor.QuickActions;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.UI;

namespace GuitarAR.Modes.Songs.EditorTools
{
    /// <summary>Generates the Songs prefab. Change this, not the prefab.</summary>
    public static class SongsPrefabBuilder
    {
        const string PrefabPath = "Assets/GuitarAR/Modes/Songs/Resources/GuitarARModes/Songs.prefab";
        const int Rows = 5;

        [MenuItem("Guitar AR/Modes/Build Songs prefab")]
        public static void Build()
        {
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            Directory.CreateDirectory(Path.GetDirectoryName(PrefabPath));
            AssetDatabase.Refresh();

            var root = new GameObject("Songs");
            var mode = root.AddComponent<SongsMode>();
            // 0.5 by 0.34 metres. Seen from 0.55 metres that is about 49 by 34 degrees.
            var canvas = new GameObject("Panel", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
            canvas.transform.SetParent(root.transform, false);
            canvas.GetComponent<Canvas>().renderMode = RenderMode.WorldSpace;
            canvas.GetComponent<CanvasScaler>().dynamicPixelsPerUnit = 2;
            var panel = canvas.GetComponent<RectTransform>();
            panel.sizeDelta = new Vector2(1000, 680);
            panel.localScale = Vector3.one * 0.0005f;
            Box(panel, "Background", 0, 0, 1000, 680).gameObject.AddComponent<Image>().color = new Color(0.07f, 0.08f, 0.11f, 0.94f);

            Button[] shelves = new[] { "Classics", "Exercises", "My files" }
                .Select((label, i) => MakeButton(panel, label, 24 + i * 322, 24, 308, 76, TextAlignmentOptions.Center)).ToArray();
            Button[] rows = Enumerable.Range(1, Rows)
                .Select(i => MakeButton(panel, "Song " + i, 24, 28 + i * 92, 520, 80, TextAlignmentOptions.Left)).ToArray();
            Button previous = MakeButton(panel, "Previous", 24, 580, 170, 76, TextAlignmentOptions.Center);
            Button next = MakeButton(panel, "Next", 374, 580, 170, 76, TextAlignmentOptions.Center);
            TMP_Text page = MakeText(panel, "Page", 204, 580, 160, 76, 30, TextAlignmentOptions.Center);
            TMP_Text details = MakeText(panel, "Details", 574, 120, 402, 536, 36, TextAlignmentOptions.TopLeft);
            details.enableAutoSizing = true;
            details.fontSizeMin = 24;
            details.fontSizeMax = 36;
            details.overflowMode = TextOverflowModes.Ellipsis;

            var so = new SerializedObject(mode);
            so.FindProperty("displayName").stringValue = "Songs";
            so.FindProperty("menuOrder").intValue = 150;
            so.FindProperty("exclusive").boolValue = false;
            Fill(so.FindProperty("shelves"), shelves);
            Fill(so.FindProperty("rows"), rows);
            so.FindProperty("previous").objectReferenceValue = previous;
            so.FindProperty("next").objectReferenceValue = next;
            so.FindProperty("page").objectReferenceValue = page;
            so.FindProperty("details").objectReferenceValue = details;
            so.ApplyModifiedPropertiesWithoutUndo();

            // The app's scene already has the module that passes touches to canvases.
            QuickActionsAPI.AddPokeCanvasInteraction(canvas, false);
            QuickActionsAPI.AddRayCanvasInteraction(canvas, false);
            PrefabUtility.SaveAsPrefabAsset(root, PrefabPath);
            Object.DestroyImmediate(root);
            Debug.Log("GUITAR_AR_SONGS_PREFAB_OK");
        }

        static void Fill(SerializedProperty array, Button[] values)
        {
            array.arraySize = values.Length;
            for (int i = 0; i < values.Length; i++) array.GetArrayElementAtIndex(i).objectReferenceValue = values[i];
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

        static Button MakeButton(Transform parent, string label, float x, float y, float width, float height, TextAlignmentOptions alignment)
        {
            RectTransform rect = Box(parent, label, x, y, width, height);
            var image = rect.gameObject.AddComponent<Image>();
            image.color = new Color(0.20f, 0.22f, 0.28f);
            var button = rect.gameObject.AddComponent<Button>();
            button.targetGraphic = image;
            TMP_Text text = MakeText(rect, "Label", 16, 6, width - 32, height - 12, 32, alignment);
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
    }
}
