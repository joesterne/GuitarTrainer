using System;
using System.Collections.Generic;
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
        const int ButtonCount = 10, Width = 1600, Height = 1000, Tile = 380;

        [MenuItem("Guitar AR/Fret overlay/Rebuild everything")]
        public static void BuildAll()
        {
            AllowCamera();
            BuildPrefab();
            GuitarMaterial();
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

        static Material MarkMaterial() => Material(MaterialPath, "Guitar AR/Fret Mark");
        static Material GuitarMaterial() => Material(Folder + "Shaders/VirtualGuitar.mat", "Guitar AR/Virtual Guitar");

        static Material Material(string path, string shader)
        {
            var material = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (material != null) return material;
            material = new Material(Shader.Find(shader));
            AssetDatabase.CreateAsset(material, path);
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

        /// <summary>Draws the overlay on a drawn guitar, seen from the player's eyes, for checking without a headset.</summary>
        [MenuItem("Guitar AR/Fret overlay/Render preview")]
        public static void RenderPreview()
        {
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            GuitarMaterial();
            GuitarNeckShape shape;
            var neck = new GuitarNeck();
            neck.Publish(new Pose(new Vector3(-0.30f, 1.16f, 0.34f), Quaternion.LookRotation(new Vector3(1f, -0.2f, 0f), new Vector3(0f, 0.75f, 1f))));

            var view = new GameObject("Marks", typeof(MeshFilter), typeof(MeshRenderer)).AddComponent<FretboardView>();
            view.GetComponent<MeshRenderer>().sharedMaterial = MarkMaterial();
            GameObject guitar = null;
            var camera = new GameObject("Eye").AddComponent<Camera>();
            camera.nearClipPlane = 0.05f;
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = new Color(0.27f, 0.31f, 0.36f);
            camera.transform.position = new Vector3(0f, 1.62f, 0.52f);
            Directory.CreateDirectory("Builds/Previews");

            var styles = new Texture2D(Width, Tile * 2, TextureFormat.RGB24, false);
            foreach (GuitarStyle style in GuitarStyle.All)
            {
                VirtualGuitar.Remove(guitar);
                neck.Shape = shape = style.Neck(false);
                guitar = VirtualGuitar.Create(style.Kind, shape, view.transform);
                view.Follow(neck);
                IEnumerable<FretNote> chord = ChordShape.Beginner[2].Notes;
                string name = style.Kind.ToString();

                // As the player sees the neck, and the line-up step.
                camera.transform.position = new Vector3(0f, 1.62f, 0.52f);
                camera.transform.LookAt(neck.Pose.position + neck.Pose.rotation * new Vector3(0f, 0f, 0.09f), Vector3.up);
                camera.fieldOfView = 20f;
                view.Show(shape, chord, false);
                Save(Picture(camera, Width, Height), name + "-chord");
                camera.transform.LookAt(neck.Pose.position + neck.Pose.rotation * new Vector3(0f, 0f, 0.17f), Vector3.up);
                camera.fieldOfView = 44f;
                view.Show(shape, null, true);
                Save(Picture(camera, Width, Height), name + "-align");

                // The whole guitar, as someone facing the player sees it.
                camera.transform.position = neck.Pose.position + neck.Pose.rotation * new Vector3(0.12f, 1.35f, 0.22f);
                camera.transform.LookAt(neck.Pose.position + neck.Pose.rotation * new Vector3(0.01f, 0f, 0.325f), neck.Pose.rotation * new Vector3(1f, 0f, -0.05f));
                camera.fieldOfView = 28.5f;
                view.Show(shape, chord, false);
                Save(Picture(camera, Width, Height), name + "-whole");
                int place = (int)style.Kind;
                camera.fieldOfView = 22f;
                styles.SetPixels(place % 2 * Width / 2, (1 - place / 2) * Tile, Width / 2, Tile, Picture(camera, Width / 2, Tile).GetPixels());
            }
            Save(styles, "all");
            Debug.Log("GUITAR_AR_PREVIEW_OK");
        }

        static void Save(Texture2D image, string name) => File.WriteAllBytes($"Builds/Previews/guitar-{name}.png", image.EncodeToPNG());

        static Texture2D Picture(Camera camera, int width, int height)
        {
            // Drawn at twice the size, because strings are thinner than a pixel.
            var large = new RenderTexture(width * 2, height * 2, 24) { antiAliasing = 8 };
            var smooth = new RenderTexture(width, height, 0);
            camera.targetTexture = large;
            camera.Render();
            Graphics.Blit(large, smooth);
            RenderTexture.active = smooth;
            var image = new Texture2D(width, height, TextureFormat.RGB24, false);
            image.ReadPixels(new Rect(0, 0, width, height), 0, 0);
            image.Apply();
            RenderTexture.active = null;
            camera.targetTexture = null;
            return image;
        }
    }
}
