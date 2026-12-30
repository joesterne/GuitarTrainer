using System;
using System.IO;
using System.Linq;
using GuitarAR.Hands;
using Oculus.Interaction.Editor.QuickActions;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace GuitarAR.Modes.Chords.EditorTools
{
    /// <summary>Generates the chord library's prefab and material, and pictures to check it without a headset.</summary>
    public static class ChordLibraryBuilder
    {
        const string Folder = "Assets/GuitarAR/Modes/Chords/";
        const string PrefabPath = Folder + "Resources/GuitarARModes/ChordLibrary.prefab";
        const string HandMaterialPath = "Assets/GuitarAR/Hands/GiantHand.mat";
        static readonly string[] TypeLabels = { "major", "minor", "7", "major 7", "minor 7", "sus2", "sus4", "5 (power)", "dim", "aug" };

        [MenuItem("Guitar AR/Chords/Build chord library prefab")]
        public static void Build()
        {
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            Directory.CreateDirectory(Path.GetDirectoryName(PrefabPath));
            AssetDatabase.Refresh();

            var root = new GameObject("ChordLibrary");
            var mode = root.AddComponent<ChordLibraryMode>();
            var canvas = new GameObject("Panel", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
            canvas.transform.SetParent(root.transform, false);
            canvas.GetComponent<Canvas>().renderMode = RenderMode.WorldSpace;
            canvas.GetComponent<CanvasScaler>().dynamicPixelsPerUnit = 2;
            var panel = canvas.GetComponent<RectTransform>();
            // 0.38 by 0.27 metres.
            panel.sizeDelta = new Vector2(1000, 710);
            panel.localScale = Vector3.one * 0.00038f;
            Box(panel, "Background", 0, 0, 1000, 710).gameObject.AddComponent<Image>().color = new Color(0.07f, 0.08f, 0.11f, 0.94f);

            Button[] roots = Chord.RootNames.Select((label, i) => MakeButton(panel, label, 24 + i % 6 * 160, 24 + i / 6 * 88, 152, 78, 36)).ToArray();
            Button[] types = TypeLabels.Select((label, i) => MakeButton(panel, label, 24 + i % 5 * 192, 212 + i / 5 * 88, 184, 78, 32)).ToArray();
            for (int i = 0; i < types.Length; i++) types[i].name = ((ChordType)i).ToString();
            TMP_Text details = MakeText(panel, "Details", 32, 400, 440, 190, 46, TextAlignmentOptions.Left);
            TMP_Text fingering = MakeText(panel, "Fingering", 480, 400, 496, 190, 54, TextAlignmentOptions.Left);
            Button previous = MakeButton(panel, "Previous shape", 24, 608, 232, 78, 28), next = MakeButton(panel, "Next shape", 264, 608, 232, 78, 28);
            Button whose = MakeButton(panel, "Show my hands", 504, 608, 232, 78, 28), handedness = MakeButton(panel, "Right-handed", 744, 608, 232, 78, 28);

            var so = new SerializedObject(mode);
            so.FindProperty("displayName").stringValue = "Chord library";
            so.FindProperty("menuOrder").intValue = 350;
            so.FindProperty("exclusive").boolValue = false;
            Fill(so.FindProperty("roots"), roots);
            Fill(so.FindProperty("types"), types);
            foreach ((string field, Object value) in new (string, Object)[]
                     { ("previous", previous), ("next", next), ("whoseHands", whose), ("handedness", handedness), ("details", details),
                       ("fingering", fingering), ("handMaterial", HandMaterial()), ("neckMaterial", NeckMaterial()) })
                so.FindProperty(field).objectReferenceValue = value ? value : throw new InvalidOperationException(field + " has nothing to refer to");
            so.ApplyModifiedPropertiesWithoutUndo();

            // The app's scene already has the module that passes touches to canvases.
            QuickActionsAPI.AddPokeCanvasInteraction(canvas, false);
            QuickActionsAPI.AddRayCanvasInteraction(canvas, false);
            PrefabUtility.SaveAsPrefabAsset(root, PrefabPath, out bool saved);
            Object.DestroyImmediate(root);
            if (!saved) throw new InvalidOperationException("Could not save " + PrefabPath);
            Debug.Log("GUITAR_AR_CHORDS_OK");
        }

        static Material HandMaterial() => AssetDatabase.LoadAssetAtPath<Material>(HandMaterialPath);

        static Material NeckMaterial()
        {
            const string path = Folder + "ChordNeck.mat";
            var material = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (material != null) return material;
            material = new Material(Shader.Find("Guitar AR/Chord Neck"));
            AssetDatabase.CreateAsset(material, path);
            return material;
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

        static Button MakeButton(Transform parent, string label, float x, float y, float width, float height, float size)
        {
            RectTransform rect = Box(parent, label, x, y, width, height);
            var image = rect.gameObject.AddComponent<Image>();
            image.color = new Color(0.20f, 0.22f, 0.28f);
            var button = rect.gameObject.AddComponent<Button>();
            button.targetGraphic = image;
            TMP_Text text = MakeText(rect, "Label", 6, 6, width - 12, height - 12, size, TextAlignmentOptions.Center);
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

        /// <summary>Saves pictures of a few chords as the player sees them across the room.</summary>
        [MenuItem("Guitar AR/Chords/Render previews")]
        public static void RenderPreviews()
        {
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            Directory.CreateDirectory("Builds/Previews");
            var camera = new GameObject("Eye").AddComponent<Camera>();
            camera.transform.position = new Vector3(0f, 1.5f, 0f);
            // About what VR Glasses show.
            camera.fieldOfView = 54f;
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = new Color(0.27f, 0.31f, 0.36f);

            const int width = 760, height = 700;
            (int root, ChordType type, int voicing, GiantHandView view, bool left)[] shots =
            {
                (0, ChordType.Major, 0, GiantHandView.Mirror, false), (7, ChordType.Major, 0, GiantHandView.Mirror, false),
                (9, ChordType.Major, 0, GiantHandView.Mirror, false), (2, ChordType.Major, 0, GiantHandView.Mirror, false),
                (4, ChordType.Minor, 0, GiantHandView.Mirror, false), (5, ChordType.Major, 1, GiantHandView.Mirror, false),
                (11, ChordType.Seventh, 0, GiantHandView.Mirror, false), (1, ChordType.Minor, 0, GiantHandView.Mirror, false),
                (0, ChordType.Major, 0, GiantHandView.SameAsMine, false), (5, ChordType.Major, 1, GiantHandView.SameAsMine, false),
                (0, ChordType.Major, 0, GiantHandView.Mirror, true), (0, ChordType.Major, 0, GiantHandView.SameAsMine, true)
            };
            var sheet = new Texture2D(width * 4, height * 3, TextureFormat.RGB24, false);
            var target = new RenderTexture(width, height, 24) { antiAliasing = 4 };
            camera.targetTexture = target;
            for (int i = 0; i < shots.Length; i++)
            {
                var (root, type, voicing, view, left) = shots[i];
                var chord = new Chord(root, type);
                // A new one each time, because a skinned mesh only follows its bones once per frame.
                ChordDisplay display = ChordDisplay.Create(null, HandMaterial(), NeckMaterial());
                GuitarNeckShape shape = GuitarNeckShape.Standard;
                shape.LeftHanded = left;
                display.Show(chord.Name, ChordShapes.For(chord)[voicing], shape);
                display.Follow(new Pose(new Vector3(0f, 1.4f, 3f), Quaternion.identity), 6f, 3f, view, 10f);
                foreach (TMP_Text text in display.GetComponentsInChildren<TMP_Text>()) text.ForceMeshUpdate();
                camera.Render();
                RenderTexture.active = target;
                sheet.ReadPixels(new Rect(0, 0, width, height), i % 4 * width, (2 - i / 4) * height);
                Object.DestroyImmediate(display.gameObject);
            }
            sheet.Apply();
            File.WriteAllBytes("Builds/Previews/chords.png", sheet.EncodeToPNG());

            // The panel, from where the player's eyes are.
            var modes = new GameObject("Modes").AddComponent<ModeHost>();
            modes.Initialise(new PracticeContext(modes.gameObject.AddComponent<HandTracker>(), modes, camera.transform, null));
            modes.Start(modes.Available.Single(m => m is ChordLibraryMode));
            var mode = Object.FindAnyObjectByType<ChordLibraryMode>();
            mode.Choose(new Chord(6, ChordType.Seventh));
            foreach (TMP_Text text in mode.GetComponentsInChildren<TMP_Text>()) text.ForceMeshUpdate();
            var close = new RenderTexture(1200, 900, 24) { antiAliasing = 4 };
            camera.targetTexture = close;
            camera.fieldOfView = 32f;
            camera.transform.LookAt(mode.transform);
            camera.Render();
            RenderTexture.active = close;
            var panel = new Texture2D(close.width, close.height, TextureFormat.RGB24, false);
            panel.ReadPixels(new Rect(0, 0, close.width, close.height), 0, 0);
            File.WriteAllBytes("Builds/Previews/chord-panel.png", panel.EncodeToPNG());
            RenderTexture.active = null;
            camera.targetTexture = null;
            Debug.Log("GUITAR_AR_PREVIEW_OK");
        }

        public static void BuildAndPreview()
        {
            Build();
            RenderPreviews();
        }
    }
}
