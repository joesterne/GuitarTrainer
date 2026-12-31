using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Oculus.Interaction;
using Oculus.Interaction.Editor.QuickActions;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace GuitarAR.Modes.Amp.EditorTools
{
    /// <summary>Generates the amp's prefab, pictures of it, and sound samples. Change this, not the prefab.</summary>
    public static class AmpBuilder
    {
        const string Folder = "Assets/GuitarAR/Modes/Amp/";
        const string PrefabPath = Folder + "Resources/GuitarARModes/Amp.prefab";
        const float Pixel = 0.0005f;

        static Material _cover, _cloth, _strip, _metal, _mark, _dark, _cone, _lamp;

        [MenuItem("Guitar AR/Modes/Build Amp prefab")]
        public static void Build()
        {
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            Directory.CreateDirectory(Path.GetDirectoryName(PrefabPath));
            AssetDatabase.Refresh();
            _cover = MaterialAt("AmpCover", new Color(0.055f, 0.055f, 0.062f), 1);
            _cloth = MaterialAt("AmpCloth", new Color(0.23f, 0.17f, 0.10f), 2);
            _strip = MaterialAt("AmpStrip", new Color(0.55f, 0.42f, 0.20f), 0);
            _metal = MaterialAt("AmpMetal", new Color(0.62f, 0.62f, 0.64f), 0);
            _mark = MaterialAt("AmpMark", new Color(0.95f, 0.93f, 0.86f), 0);
            _dark = MaterialAt("AmpDark", new Color(0.02f, 0.02f, 0.022f), 0);
            _cone = MaterialAt("AmpCone", new Color(0.09f, 0.075f, 0.06f), 0);
            _lamp = MaterialAt("AmpLamp", new Color(0.25f, 0.03f, 0.02f), 0, 1);

            var root = new GameObject("Amp");
            var mode = root.AddComponent<AmpMode>();

            // ---- The amp in the room. Its origin is on the floor, and its front faces -z. ----
            var amp = new GameObject("Amp in the room");
            amp.transform.SetParent(root.transform, false);
            var grab = amp.AddComponent<AmpGrab>();
            var cabinet = amp.AddComponent<AmpCabinet>();
            // The handle comes first, because pointing from afar uses the first collider: a pinch while
            // playing must not drag the amp away.
            BoxCollider handle = Collide(amp, new Vector3(0.34f, 0.09f, 0.14f)), body = Collide(amp, Vector3.one);

            var knobs = new List<Transform>();
            var cones = new List<Transform>();
            var lamps = new List<Renderer>();
            Vector3[] sizes = { new Vector3(0.56f, 0.48f, 0.25f), new Vector3(0.72f, 0.96f, 0.34f), new Vector3(0.38f, 0.36f, 0.24f) };
            GameObject small = Box(amp.transform, "Small speaker", sizes[0], 0, new[] { Vector2.zero }, 0.145f, knobs, cones, lamps);
            GameObject big = Box(amp.transform, "Big speaker", sizes[1], 0.24f, new[] { new Vector2(-1, -1), new Vector2(1, -1), new Vector2(-1, 1), new Vector2(1, 1) }, 0.14f, knobs, cones, lamps);
            GameObject none = Box(amp.transform, "No speaker colour", sizes[2], 0, new[] { Vector2.zero }, 0.095f, knobs, cones, lamps);

            var sound = new GameObject("Sound", typeof(AudioSource));
            sound.transform.SetParent(amp.transform, false);
            sound.transform.localPosition = new Vector3(0, 0.3f, -0.15f);
            var source = sound.GetComponent<AudioSource>();
            source.playOnAwake = false;
            source.spatialBlend = 1;
            source.spread = 40;
            source.dopplerLevel = 0;
            source.priority = 0;
            source.rolloffMode = AudioRolloffMode.Logarithmic;
            source.minDistance = 1.5f;
            source.maxDistance = 30;
            var speaker = sound.AddComponent<AmpSpeaker>();

            List<GameObject> _ = QuickActionsAPI.AddGrabInteraction(amp);
            QuickActionsAPI.AddRayGrabInteraction(amp);
            var grabbable = amp.GetComponent<Grabbable>();
            Assign(grabbable, ("_oneGrabTransformer", grab), ("_twoGrabTransformer", grab), ("_targetTransform", amp.transform));
            var so = new SerializedObject(grabbable);
            so.FindProperty("_throwWhenUnselected").boolValue = false;
            so.FindProperty("_maxGrabPoints").intValue = 1;
            so.ApplyModifiedPropertiesWithoutUndo();

            so = new SerializedObject(cabinet);
            Fill(so.FindProperty("boxes"), new Object[] { small, big, none });
            Fill(so.FindProperty("knobs"), knobs);
            Fill(so.FindProperty("cones"), cones);
            Fill(so.FindProperty("lamps"), lamps);
            so.FindProperty("handle").objectReferenceValue = handle;
            so.FindProperty("body").objectReferenceValue = body;
            SerializedProperty list = so.FindProperty("sizes");
            list.arraySize = sizes.Length;
            for (int i = 0; i < sizes.Length; i++) list.GetArrayElementAtIndex(i).vector3Value = sizes[i];
            so.ApplyModifiedPropertiesWithoutUndo();

            // ---- The panel within reach: 0.5 by 0.34 metres, like the Songs panel. ----
            var canvas = new GameObject("Panel", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
            canvas.transform.SetParent(root.transform, false);
            canvas.GetComponent<Canvas>().renderMode = RenderMode.WorldSpace;
            canvas.GetComponent<CanvasScaler>().dynamicPixelsPerUnit = 2;
            var panel = canvas.GetComponent<RectTransform>();
            panel.sizeDelta = new Vector2(1000, 680);
            panel.localScale = Vector3.one * Pixel;
            Image background = Place(panel, "Background", 0, 0, 1000, 680).gameObject.AddComponent<Image>();
            background.color = new Color(0.07f, 0.08f, 0.11f, 0.94f);

            Button[] presets = AmpSettings.PresetNames.Select((name, i) => MakeButton(panel, name, 24 + i * 241, 22, 229, 72)).ToArray();
            AmpKnob[] dials = Enumerable.Range(0, AmpSettings.Knobs).Select(i => MakeKnob(panel, ((Knob)i).ToString(), 24 + i * 160.4f, 106)).ToArray();
            Button[] speakers = new[] { "Small speaker", "Big speaker", "No speaker" }
                .Select((name, i) => MakeButton(panel, name, 24 + i * 321.5f, 392, 309, 70)).ToArray();
            Button record = MakeButton(panel, "Record", 24, 474, 229, 76), play = MakeButton(panel, "Play", 265, 474, 229, 76);
            Button live = MakeButton(panel, "Live", 506, 474, 229, 76), check = MakeButton(panel, "Check delay", 747, 474, 229, 76);
            TMP_Text status = MakeText(panel, "Status", 28, 558, 944, 114, 32, TextAlignmentOptions.Center);
            status.enableAutoSizing = true;
            status.fontSizeMin = 26;
            status.fontSizeMax = 34;

            QuickActionsAPI.AddPokeCanvasInteraction(canvas, false);
            QuickActionsAPI.AddRayCanvasInteraction(canvas, false);

            Assign(mode, ("speaker", speaker), ("cabinet", cabinet), ("grab", grab), ("panel", panel), ("record", record), ("play", play),
                ("live", live), ("check", check), ("status", status));
            so = new SerializedObject(mode);
            so.FindProperty("displayName").stringValue = "Amp";
            so.FindProperty("menuOrder").intValue = 350;
            so.FindProperty("exclusive").boolValue = false;
            Fill(so.FindProperty("knobs"), dials);
            Fill(so.FindProperty("presets"), presets);
            Fill(so.FindProperty("speakers"), speakers);
            so.ApplyModifiedPropertiesWithoutUndo();

            PrefabUtility.SaveAsPrefabAsset(root, PrefabPath);
            AssetDatabase.SaveAssets();
            Object.DestroyImmediate(root);
            Debug.Log("GUITAR_AR_AMP_PREFAB_OK");
        }

        /// <summary>One amp. If it has a head, that is a separate box on top with the knobs on it.</summary>
        static GameObject Box(Transform parent, string name, Vector3 size, float head, Vector2[] speakers, float radius,
            List<Transform> knobs, List<Transform> cones, List<Renderer> lamps)
        {
            var box = new GameObject(name);
            box.transform.SetParent(parent, false);
            Transform t = box.transform;
            float front = -size.z / 2, stripHeight = Mathf.Min(0.085f, size.y * 0.2f);
            float cabinet = size.y - head;
            Block(t, "Cover", _cover, new Vector3(0, cabinet / 2, 0), new Vector3(size.x, cabinet, size.z));
            float stripY = size.y - 0.025f - stripHeight / 2, stripWidth = size.x - 0.05f, stripFront = front;
            if (head > 0)
            {
                float depth = size.z * 0.8f, width = size.x * 0.92f;
                stripFront = -depth / 2;
                stripWidth = width - 0.06f;
                Block(t, "Head", _cover, new Vector3(0, cabinet + 0.006f + head / 2, 0), new Vector3(width, head - 0.012f, depth));
                Block(t, "Head cloth", _cloth, new Vector3(0, cabinet + 0.068f, stripFront - 0.002f), new Vector3(width - 0.06f, 0.085f, 0.006f));
            }
            Block(t, "Strip", _strip, new Vector3(0, stripY, stripFront - 0.002f), new Vector3(stripWidth, stripHeight, 0.006f));

            float clothTop = head > 0 ? cabinet - 0.03f : stripY - stripHeight / 2 - 0.02f, clothBottom = 0.03f;
            float clothY = (clothTop + clothBottom) / 2, clothHeight = clothTop - clothBottom, clothWidth = size.x - 0.06f;
            Block(t, "Cloth", _cloth, new Vector3(0, clothY, front - 0.001f), new Vector3(clothWidth, clothHeight, 0.004f));
            radius = Mathf.Min(radius, clothHeight / (speakers.Length > 1 ? 4 : 2) - 0.012f);
            foreach (Vector2 at in speakers)
            {
                var place = new GameObject("Speaker").transform;
                place.SetParent(t, false);
                place.localPosition = new Vector3(at.x * clothWidth / 4, clothY + at.y * clothHeight / 4, front - 0.004f);
                Disc(place, "Rim", _metal, 0, radius, 0.006f);
                Disc(place, "Edge", _dark, -0.002f, radius * 0.93f, 0.006f);
                var cone = new GameObject("Cone").transform;
                cone.SetParent(place, false);
                Disc(cone, "Paper", _cone, -0.004f, radius * 0.80f, 0.006f);
                Disc(cone, "Cap", _dark, -0.008f, radius * 0.28f, 0.008f);
                cones.Add(cone);
            }

            float step = (stripWidth - 0.05f) / AmpSettings.Knobs, knob = Mathf.Min(0.018f, step * 0.36f);
            for (int i = 0; i < AmpSettings.Knobs; i++)
            {
                var turn = new GameObject(((Knob)i).ToString()).transform;
                turn.SetParent(t, false);
                turn.localPosition = new Vector3(-stripWidth / 2 + 0.008f + step * (i + 0.5f), stripY, stripFront - 0.005f);
                Disc(turn, "Knob", _dark, -0.008f, knob, 0.018f);
                Block(turn, "Mark", _mark, new Vector3(0, knob * 0.55f, -0.0175f), new Vector3(knob * 0.18f, knob * 0.8f, 0.002f));
                knobs.Add(turn);
            }
            lamps.Add(Disc(t, "Lamp", _lamp, stripFront - 0.007f, 0.008f, 0.008f, new Vector3(stripWidth / 2 - 0.022f, stripY, 0)));

            foreach (float x in new[] { -0.11f, 0.11f }) Block(t, "Handle end", _metal, new Vector3(x, size.y + 0.012f, 0), new Vector3(0.025f, 0.026f, 0.03f));
            Block(t, "Handle", _dark, new Vector3(0, size.y + 0.03f, 0), new Vector3(0.245f, 0.014f, 0.032f));
            foreach (float x in new[] { -1, 1 })
                foreach (float z in new[] { -1, 1 })
                    foreach (float y in new[] { 0f, cabinet })
                        Block(t, "Corner", _metal, new Vector3(x * (size.x / 2 - 0.012f), y == 0 ? 0.012f : y - 0.012f, z * (size.z / 2 - 0.012f)), Vector3.one * 0.028f);
            return box;
        }

        static AmpKnob MakeKnob(Transform parent, string name, float x, float y)
        {
            const float width = 149;
            RectTransform all = Place(parent, name, x, y, width, 274);
            // Clear, but it feels touches, so the whole area above the buttons can be slid on.
            RectTransform touch = Place(all, "Touch", 0, 0, width, 196);
            touch.gameObject.AddComponent<Image>().color = new Color(0.11f, 0.12f, 0.16f);
            var knob = all.gameObject.AddComponent<AmpKnob>();
            MakeText(all, "Name", 0, 4, width, 36, 30, TextAlignmentOptions.Center).text = name;
            var circle = AssetDatabase.LoadAssetAtPath<Sprite>(Circle());

            RectTransform dial = Place(all, "Dial", width / 2 - 56, 42, 112, 112);
            dial.pivot = new Vector2(0.5f, 0.5f);
            dial.anchoredPosition = new Vector2(width / 2, -98);
            Image face = dial.gameObject.AddComponent<Image>();
            face.sprite = circle;
            face.color = new Color(0.33f, 0.36f, 0.44f);
            face.raycastTarget = false;
            RectTransform mark = Place(dial, "Mark", 51, 8, 10, 40);
            var line = mark.gameObject.AddComponent<Image>();
            line.color = new Color(1f, 0.82f, 0.45f);
            line.raycastTarget = false;
            TMP_Text number = MakeText(all, "Number", 0, 156, width, 36, 30, TextAlignmentOptions.Center);
            Button less = MakeButton(all, "Less", 0, 202, 71, 68), more = MakeButton(all, "More", 78, 202, 71, 68);
            less.GetComponentInChildren<TMP_Text>().text = "-";
            more.GetComponentInChildren<TMP_Text>().text = "+";
            foreach (Button b in new[] { less, more }) b.GetComponentInChildren<TMP_Text>().fontSize = 46;
            Assign(knob, ("dial", dial), ("less", less), ("more", more), ("number", number));
            return knob;
        }

        /// <summary>A smooth white disc. Unity's own round sprite is only a few pixels wide.</summary>
        static string Circle()
        {
            const string path = Folder + "Shaders/Circle.png";
            if (File.Exists(path)) return path;
            const int size = 256;
            var image = new Texture2D(size, size, TextureFormat.RGBA32, false);
            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                {
                    float from = Vector2.Distance(new Vector2(x + 0.5f, y + 0.5f), Vector2.one * size / 2);
                    image.SetPixel(x, y, new Color(1, 1, 1, Mathf.Clamp01(size / 2 - 1 - from)));
                }
            File.WriteAllBytes(path, image.EncodeToPNG());
            AssetDatabase.ImportAsset(path);
            var importer = (TextureImporter)AssetImporter.GetAtPath(path);
            importer.textureType = TextureImporterType.Sprite;
            importer.spriteImportMode = SpriteImportMode.Single;
            importer.mipmapEnabled = true;
            importer.alphaIsTransparency = true;
            importer.SaveAndReimport();
            return path;
        }

        static Material MaterialAt(string name, Color colour, float pattern, float glow = 0)
        {
            string path = Folder + "Shaders/" + name + ".mat";
            var material = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (material == null) AssetDatabase.CreateAsset(material = new Material(Shader.Find("Guitar AR/Amp")), path);
            material.SetColor("_Color", colour);
            material.SetFloat("_Pattern", pattern);
            material.SetFloat("_Glow", glow);
            EditorUtility.SetDirty(material);
            return material;
        }

        static void Block(Transform parent, string name, Material material, Vector3 at, Vector3 size) =>
            Shape(Resources.GetBuiltinResource<Mesh>("Cube.fbx"), parent, name, material, at, size, Quaternion.identity);

        /// <summary>A flat cylinder that faces the player.</summary>
        static Renderer Disc(Transform parent, string name, Material material, float z, float radius, float thickness, Vector3 at = default) =>
            Shape(Round(), parent, name, material, at + new Vector3(0, 0, z), new Vector3(radius, radius, thickness), Quaternion.identity);

        static Renderer Shape(Mesh mesh, Transform parent, string name, Material material, Vector3 at, Vector3 size, Quaternion rotation)
        {
            var shape = new GameObject(name, typeof(MeshFilter), typeof(MeshRenderer));
            shape.GetComponent<MeshFilter>().sharedMesh = mesh;
            shape.transform.SetParent(parent, false);
            shape.transform.localPosition = at;
            shape.transform.localRotation = rotation;
            shape.transform.localScale = size;
            var renderer = shape.GetComponent<MeshRenderer>();
            renderer.sharedMaterial = material;
            return renderer;
        }

        /// <summary>A disc of radius 1 and thickness 1 without a back. Unity's own cylinder has visible corners at this size.</summary>
        static Mesh Round()
        {
            const string path = Folder + "Shaders/Round.asset";
            var mesh = AssetDatabase.LoadAssetAtPath<Mesh>(path);
            if (mesh != null) return mesh;
            const int sides = 48;
            var points = new List<Vector3>();
            var normals = new List<Vector3>();
            var corners = new List<int>();
            for (int i = 0; i <= sides; i++)
            {
                float angle = i * 2 * Mathf.PI / sides;
                var away = new Vector3(Mathf.Cos(angle), Mathf.Sin(angle), 0);
                points.AddRange(new[] { away + Vector3.back * 0.5f, away + Vector3.back * 0.5f, away + Vector3.forward * 0.5f });
                normals.AddRange(new[] { Vector3.back, away, away });
                if (i == sides) break;
                int a = i * 3, b = a + 3;
                if (i > 0 && i < sides - 1) corners.AddRange(new[] { 0, b, a });
                corners.AddRange(new[] { a + 1, b + 1, a + 2, b + 1, b + 2, a + 2 });
            }
            mesh = new Mesh { name = "Round" };
            mesh.SetVertices(points);
            mesh.SetNormals(normals);
            mesh.SetTriangles(corners, 0);
            mesh.RecalculateBounds();
            AssetDatabase.CreateAsset(mesh, path);
            return mesh;
        }

        static BoxCollider Collide(GameObject on, Vector3 size)
        {
            var collider = on.AddComponent<BoxCollider>();
            collider.size = size;
            collider.isTrigger = true;
            return collider;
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

        static Button MakeButton(Transform parent, string label, float x, float y, float width, float height)
        {
            RectTransform rect = Place(parent, label, x, y, width, height);
            var image = rect.gameObject.AddComponent<Image>();
            image.color = new Color(0.20f, 0.22f, 0.28f);
            var button = rect.gameObject.AddComponent<Button>();
            button.targetGraphic = image;
            TMP_Text text = MakeText(rect, "Label", 6, 6, width - 12, height - 12, 32, TextAlignmentOptions.Center);
            text.text = label;
            text.textWrappingMode = TextWrappingModes.NoWrap;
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

        static void Fill<T>(SerializedProperty array, IReadOnlyList<T> values) where T : Object
        {
            array.arraySize = values.Count;
            for (int i = 0; i < values.Count; i++) array.GetArrayElementAtIndex(i).objectReferenceValue = values[i];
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

        // ---- Pictures and sound samples ----

        /// <summary>Command line entry point.</summary>
        public static void BuildAndPreview()
        {
            Build();
            Render();
            WriteSounds();
        }

        [MenuItem("Guitar AR/Modes/Render Amp previews")]
        public static void Render()
        {
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            Directory.CreateDirectory("Builds/Previews");
            var root = Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath));
            var cabinet = root.GetComponentInChildren<AmpCabinet>();
            var panel = root.GetComponentInChildren<Canvas>(true).transform;
            var camera = new GameObject("Eye").AddComponent<Camera>();
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = new Color(0.45f, 0.42f, 0.38f);
            camera.nearClipPlane = 0.05f;

            void Set(AmpSettings settings, string message)
            {
                cabinet.Show(settings);
                cabinet.Move(true, 0.4f);
                AmpKnob[] dials = root.GetComponentsInChildren<AmpKnob>(true);
                for (int i = 0; i < dials.Length; i++) dials[i].Value = settings[(Knob)i];
                root.GetComponentsInChildren<TMP_Text>(true).Single(t => t.name == "Status").text = message;
            }

            panel.gameObject.SetActive(false);
            for (int i = 0; i < 3; i++)
            {
                Set(AmpSettings.Preset(i == 2 ? 3 : i + 1, 0.5f), "");
                camera.transform.position = new Vector3(-0.75f, 1.15f, -1.7f);
                camera.transform.LookAt(new Vector3(0, 0.42f, 0));
                camera.fieldOfView = 38;
                Save(camera, 1200, 1200, "amp-" + ((Speaker)i).ToString().ToLowerInvariant());
            }

            // As the player sees both, seated, in the field of view of the glasses.
            panel.gameObject.SetActive(true);
            Set(AmpSettings.Preset(1, 0.5f), "Your phrase is repeating. Turn the knobs to change its sound.");
            var head = new Vector3(0, 1.2f, 0);
            panel.position = head + new Vector3(0.42f, -0.16f, 0.42f);
            panel.rotation = Quaternion.LookRotation(panel.position - head);
            cabinet.transform.position = new Vector3(0.2f, 0, 1.9f);
            cabinet.transform.rotation = Quaternion.LookRotation(new Vector3(0.2f, 0, 1.9f));
            camera.transform.position = head;
            camera.transform.rotation = Quaternion.Euler(16, 24, 0);
            camera.fieldOfView = 66;
            Save(camera, 1750, 1650, "amp-in-glasses");
            camera.transform.rotation = panel.rotation;
            camera.fieldOfView = 34;
            Save(camera, 1500, 1050, "amp-panel");
            Debug.Log("GUITAR_AR_AMP_PREVIEW_OK");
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

        /// <summary>The practice riff through every preset in turn, to listen to on a computer.</summary>
        static void WriteSounds()
        {
            const int rate = 48000;
            var all = new List<float>();
            Phrase riff = Phrase.Demo(rate);
            var plain = new float[riff.Length];
            riff.Read(plain, plain.Length);
            all.AddRange(plain.Select(s => s * 0.6f));
            for (int preset = 0; preset < AmpSettings.PresetNames.Length; preset++)
            {
                var part = (float[])plain.Clone();
                new AmpSound(rate).Process(part, part.Length, AmpSettings.Preset(preset, 0.6f));
                all.AddRange(part);
                Debug.Log($"AMP {AmpSettings.PresetNames[preset]}: loudness {Mathf.Sqrt(part.Average(s => s * s)):0.000}, peak {part.Max(Mathf.Abs):0.00}");
            }
            using var file = new BinaryWriter(File.Create("Builds/Previews/amp-presets.wav"));
            file.Write("RIFF".ToCharArray());
            file.Write(36 + all.Count * 2);
            file.Write("WAVEfmt ".ToCharArray());
            file.Write(16);
            file.Write((short)1);
            file.Write((short)1);
            file.Write(rate);
            file.Write(rate * 2);
            file.Write((short)2);
            file.Write((short)16);
            file.Write("data".ToCharArray());
            file.Write(all.Count * 2);
            foreach (float s in all) file.Write((short)(Mathf.Clamp(s, -1, 1) * 32767));
        }
    }
}
