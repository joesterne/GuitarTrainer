using System;
using System.IO;
using Oculus.Interaction.Editor.QuickActions;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace GuitarAR.Modes.FretOverlay.EditorTools
{
    /// <summary>Generates this mode's prefab, camera permission, printable stickers and preview picture.</summary>
    public static class FretOverlayBuilder
    {
        const string Folder = "Assets/GuitarAR/Modes/FretOverlay/";
        const string PrefabPath = Folder + "Resources/GuitarARModes/FretOverlay.prefab";
        const string MaterialPath = Folder + "FretMark.mat";
        const string SheetPath = "docs/guitar-stickers.pdf";
        const int ButtonCount = 10;

        [MenuItem("Guitar AR/Fret overlay/Rebuild everything")]
        public static void BuildAll()
        {
            AllowCamera();
            BuildPrefab();
            File.WriteAllBytes(SheetPath, StickerSheet.Create());
            Debug.Log("GUITAR_AR_FRET_OVERLAY_OK");
        }

        /// <summary>Adds the camera permission to the app. The player is only asked when choosing stickers.</summary>
        static void AllowCamera()
        {
            OVRProjectConfig config = OVRProjectConfig.CachedProjectConfig;
            config.isPassthroughCameraAccessEnabled = true;
            OVRProjectConfig.CommitProjectConfig(config);
            OVRManifestPreprocessor.GenerateOrUpdateAndroidManifest(silentMode: true);
            AssetDatabase.SaveAssets();
        }

        static Material MarkMaterial()
        {
            var material = AssetDatabase.LoadAssetAtPath<Material>(MaterialPath);
            if (material != null) return material;
            material = new Material(Shader.Find("Guitar AR/Fret Mark"));
            AssetDatabase.CreateAsset(material, MaterialPath);
            return material;
        }

        static void BuildPrefab()
        {
            Directory.CreateDirectory(Path.GetDirectoryName(PrefabPath));
            AssetDatabase.Refresh();
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            var root = new GameObject("FretOverlay");
            var mode = root.AddComponent<FretOverlayMode>();

            var panel = new GameObject("Panel", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
            panel.transform.SetParent(root.transform, false);
            panel.GetComponent<Canvas>().renderMode = RenderMode.WorldSpace;
            panel.GetComponent<CanvasScaler>().dynamicPixelsPerUnit = 2;
            var rect = panel.GetComponent<RectTransform>();
            rect.sizeDelta = new Vector2(620, 700);
            rect.localScale = Vector3.one * (0.31f / 620);

            var background = new GameObject("Background", typeof(RectTransform), typeof(Image));
            background.transform.SetParent(rect, false);
            background.GetComponent<Image>().color = new Color(0.07f, 0.08f, 0.11f, 0.94f);
            Fill(background.GetComponent<RectTransform>(), Vector2.zero, Vector2.one, 0);

            TMP_Text text = Text(rect, "Text", 36);
            Fill(text.rectTransform, new Vector2(0, 0.63f), Vector2.one, 24);

            var list = new GameObject("Buttons", typeof(RectTransform), typeof(GridLayoutGroup));
            list.transform.SetParent(rect, false);
            Fill(list.GetComponent<RectTransform>(), Vector2.zero, new Vector2(1, 0.63f), 24);
            var grid = list.GetComponent<GridLayoutGroup>();
            grid.cellSize = new Vector2(278, 68);
            grid.spacing = new Vector2(16, 14);

            var so = new SerializedObject(mode);
            SerializedProperty buttons = so.FindProperty("buttons");
            buttons.arraySize = ButtonCount;
            for (int i = 0; i < ButtonCount; i++)
            {
                var button = new GameObject("Fret Overlay Button " + (i + 1), typeof(RectTransform), typeof(Image), typeof(Button));
                button.transform.SetParent(list.transform, false);
                button.GetComponent<Image>().color = new Color(0.20f, 0.22f, 0.28f);
                TMP_Text label = Text(button.transform, "Label", 28);
                label.enableAutoSizing = true;
                label.fontSizeMin = 18;
                label.fontSizeMax = 28;
                Fill(label.rectTransform, Vector2.zero, Vector2.one, 6);
                buttons.GetArrayElementAtIndex(i).objectReferenceValue = button.GetComponent<Button>();
            }

            // The scene's menu already brings the event module that these need.
            QuickActionsAPI.AddPokeCanvasInteraction(panel, false);
            QuickActionsAPI.AddRayCanvasInteraction(panel, false);

            so.FindProperty("displayName").stringValue = "Fret overlay";
            so.FindProperty("menuOrder").intValue = 300;
            so.FindProperty("exclusive").boolValue = false;
            so.FindProperty("text").objectReferenceValue = text;
            so.FindProperty("markMaterial").objectReferenceValue = MarkMaterial();
            so.ApplyModifiedPropertiesWithoutUndo();
            PrefabUtility.SaveAsPrefabAsset(root, PrefabPath, out bool saved);
            Object.DestroyImmediate(root);
            if (!saved) throw new InvalidOperationException("Could not save " + PrefabPath);
        }

        static TMP_Text Text(Transform parent, string name, float size)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            var text = go.AddComponent<TextMeshProUGUI>();
            text.fontSize = size;
            text.alignment = TextAlignmentOptions.Center;
            text.raycastTarget = false;
            return text;
        }

        static void Fill(RectTransform rect, Vector2 from, Vector2 to, float margin)
        {
            rect.anchorMin = from;
            rect.anchorMax = to;
            rect.offsetMin = Vector2.one * margin;
            rect.offsetMax = Vector2.one * -margin;
        }

        /// <summary>Draws the overlay on a plain stand-in neck, seen from the player's eyes, for checking without a headset.</summary>
        [MenuItem("Guitar AR/Fret overlay/Render preview")]
        public static void RenderPreview()
        {
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            GuitarNeckShape shape = GuitarNeckShape.Standard;
            var neck = new GuitarNeck();
            neck.Publish(new Pose(new Vector3(-0.30f, 1.16f, 0.34f), Quaternion.LookRotation(new Vector3(1f, -0.2f, 0f), new Vector3(0f, 0.75f, 1f))));

            var board = GameObject.CreatePrimitive(PrimitiveType.Cube);
            board.transform.SetPositionAndRotation(neck.Pose.position + neck.Pose.rotation * new Vector3(0f, -0.011f, 0.22f), neck.Pose.rotation);
            board.transform.localScale = new Vector3(0.05f, 0.02f, 0.46f);
            board.GetComponent<Renderer>().sharedMaterial = Plain(new Color(0.20f, 0.12f, 0.07f));
            for (int fret = 0; fret <= 15; fret++)
            {
                var wire = GameObject.CreatePrimitive(PrimitiveType.Cube);
                wire.transform.SetPositionAndRotation(neck.Pose.position + neck.Pose.rotation * new Vector3(0f, 0f, shape.FretDistance(fret)), neck.Pose.rotation);
                wire.transform.localScale = new Vector3(0.048f, 0.001f, 0.0015f);
                wire.GetComponent<Renderer>().sharedMaterial = Plain(new Color(0.6f, 0.6f, 0.62f));
            }

            var view = new GameObject("Marks", typeof(MeshFilter), typeof(MeshRenderer)).AddComponent<FretboardView>();
            view.GetComponent<MeshRenderer>().sharedMaterial = MarkMaterial();
            var camera = new GameObject("Eye").AddComponent<Camera>();
            camera.nearClipPlane = 0.05f;
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = new Color(0.42f, 0.42f, 0.44f);
            camera.transform.position = new Vector3(0f, 1.62f, 0.52f);
            Directory.CreateDirectory("Builds/Previews");

            foreach ((string name, int chord, bool lines, float z, float fov) in new[]
                     { ("fret-overlay-chord", 2, false, 0.09f, 20f), ("fret-overlay-align", -1, true, 0.17f, 44f) })
            {
                camera.transform.LookAt(neck.Pose.position + neck.Pose.rotation * new Vector3(0f, 0f, z), Vector3.forward);
                camera.transform.rotation = Quaternion.LookRotation(camera.transform.forward, Vector3.up);
                camera.fieldOfView = fov;
                view.Show(shape, chord < 0 ? null : ChordShape.Beginner[chord].Notes, lines);
                view.Follow(neck);
                var target = new RenderTexture(1600, 1000, 24) { antiAliasing = 4 };
                camera.targetTexture = target;
                camera.Render();
                RenderTexture.active = target;
                var image = new Texture2D(target.width, target.height, TextureFormat.RGB24, false);
                image.ReadPixels(new Rect(0, 0, target.width, target.height), 0, 0);
                File.WriteAllBytes($"Builds/Previews/{name}.png", image.EncodeToPNG());
                RenderTexture.active = null;
                camera.targetTexture = null;
            }
            Debug.Log("GUITAR_AR_PREVIEW_OK");
        }

        static Material Plain(Color color)
        {
            var material = new Material(Shader.Find("Universal Render Pipeline/Unlit"));
            material.SetColor("_BaseColor", color);
            return material;
        }
    }
}
