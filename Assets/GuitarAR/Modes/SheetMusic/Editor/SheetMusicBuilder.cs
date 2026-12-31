using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using GuitarAR.Songs;
using Oculus.Interaction;
using Oculus.Interaction.Editor.QuickActions;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace GuitarAR.Modes.SheetMusic.EditorTools
{
    /// <summary>Generates the sheet music prefab, and pictures of it. Change this, not the prefab.</summary>
    public static class SheetMusicBuilder
    {
        const string Folder = "Assets/GuitarAR/Modes/SheetMusic/";
        const string PrefabPath = Folder + "Resources/GuitarARModes/SheetMusic.prefab";
        const string FontPath = "Assets/TextMesh Pro/Resources/Fonts & Materials/LiberationSans SDF.asset";

        // In metres. From 1.2 metres away this is 45 degrees wide, and with the bar about 34 high.
        const float Width = 1.0f, PaperHeight = 0.565f, BarHeight = 0.075f, HandleHeight = 0.035f, Depth = 0.012f;

        [MenuItem("Guitar AR/Modes/Build Sheet music prefab")]
        public static void Build()
        {
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            Directory.CreateDirectory(Path.GetDirectoryName(PrefabPath));
            AssetDatabase.Refresh();
            Material paper = MaterialAt("SheetPaper", "Guitar AR/Sheet Paper", new Color(0.90f, 0.88f, 0.82f));
            Material frame = MaterialAt("SheetFrame", "Guitar AR/Sheet Paper", new Color(0.10f, 0.11f, 0.15f));
            Material handle = MaterialAt("SheetHandle", "Guitar AR/Sheet Paper", new Color(0.62f, 0.66f, 0.74f));
            Material ink = MaterialAt("SheetInk", "Guitar AR/Sheet Ink", null), text = MaterialAt("SheetText", "Guitar AR/Sheet Text", null);

            var root = new GameObject("SheetMusic");
            var mode = root.AddComponent<SheetMusicMode>();
            var box = new GameObject("Box");
            box.transform.SetParent(root.transform, false);
            var grab = box.AddComponent<SheetGrab>();

            const float barY = -PaperHeight / 2 - BarHeight / 2, handleY = -PaperHeight / 2 - BarHeight - 0.012f - HandleHeight / 2;
            Block(box.transform, "Paper", paper, new Vector3(0, 0, Depth / 2), new Vector3(Width, PaperHeight, Depth));
            Block(box.transform, "Frame", frame, new Vector3(0, -BarHeight / 2, Depth), new Vector3(Width + 0.016f, PaperHeight + BarHeight + 0.016f, Depth));
            Block(box.transform, "Handle", handle, new Vector3(0, handleY, Depth / 2), new Vector3(0.36f, HandleHeight * 0.6f, Depth));

            // The handle comes first, because pointing from afar uses the first collider: a pinch while
            // playing must not drag the page away. Hands that touch the box can use all of them.
            Collide(box, new Vector3(0, handleY, Depth / 2), new Vector3(0.42f, HandleHeight * 1.5f, 0.03f));
            Collide(box, new Vector3(0, 0, Depth), new Vector3(Width, PaperHeight, 0.04f));

            var pageView = new GameObject("Page").AddComponent<SheetPageView>();
            pageView.transform.SetParent(box.transform, false);
            pageView.transform.localPosition = new Vector3(0, 0, -0.0015f);
            Assign(pageView, ("inkMaterial", ink), ("textMaterial", text), ("font", AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(FontPath)));

            // 1 pixel is half a millimetre, as in the Songs panel.
            RectTransform bar = MakeCanvas(box.transform, "Bar", new Vector2(Width, BarHeight), new Vector3(0, barY, -0.002f));
            float height = BarHeight / 0.0005f - 20;
            float x = 14;
            Button Add(string label, float width)
            {
                Button button = MakeButton(bar, label, x, 10, width, height);
                x += width + 14;
                return button;
            }
            Button previous = Add("Back", 210);
            TMP_Text number = MakeText(bar, "Page number", x, 10, 180, height, 42);
            x += 194;
            Button next = Add("Next", 210), view = Add("View", 310), part = Add("Part", 330);
            Button smaller = Add("Smaller", 210), bigger = Add("Bigger", 190), locked = Add("Lock", 0);
            locked.GetComponent<RectTransform>().sizeDelta = new Vector2(Width / 0.0005f - 14 - (x - 14), height);
            locked.GetComponentInChildren<TMP_Text>().rectTransform.sizeDelta = new Vector2(Width / 0.0005f - (x) - 16, height - 12);

            RectTransform notice = MakeCanvas(box.transform, "Message", new Vector2(Width * 0.8f, PaperHeight * 0.6f), new Vector3(0, 0, -0.002f));
            Object.DestroyImmediate(notice.GetComponent<GraphicRaycaster>());
            TMP_Text message = MakeText(notice, "Text", 0, 0, notice.sizeDelta.x, notice.sizeDelta.y, 72);
            message.color = new Color(0.07f, 0.07f, 0.09f);

            QuickActionsAPI.AddPokeCanvasInteraction(bar.gameObject, false);
            QuickActionsAPI.AddRayCanvasInteraction(bar.gameObject, false);

            // The two ways of grabbing share one Rigidbody and one Grabbable.
            List<GameObject> grabbing = QuickActionsAPI.AddGrabInteraction(box);
            grabbing.AddRange(QuickActionsAPI.AddRayGrabInteraction(box));
            var grabbable = box.GetComponent<Grabbable>();
            Assign(grabbable, ("_oneGrabTransformer", grab), ("_twoGrabTransformer", grab), ("_targetTransform", box.transform));
            var so = new SerializedObject(grabbable);
            // A thrown page would be hard to find again.
            so.FindProperty("_throwWhenUnselected").boolValue = false;
            so.FindProperty("_maxGrabPoints").intValue = 2;
            so.ApplyModifiedPropertiesWithoutUndo();

            Assign(mode, ("box", grab), ("page", pageView), ("previous", previous), ("next", next), ("view", view), ("part", part),
                ("smaller", smaller), ("bigger", bigger), ("locked", locked), ("pageNumber", number), ("message", message));
            so = new SerializedObject(mode);
            so.FindProperty("displayName").stringValue = "Sheet music";
            so.FindProperty("menuOrder").intValue = 200;
            so.FindProperty("exclusive").boolValue = false;
            so.FindProperty("paperSize").vector2Value = new Vector2(Width, PaperHeight);
            SerializedProperty list = so.FindProperty("grabbing");
            GameObject[] children = grabbing.Where(g => g != null && g != box).Distinct().ToArray();
            list.arraySize = children.Length;
            for (int i = 0; i < children.Length; i++) list.GetArrayElementAtIndex(i).objectReferenceValue = children[i];
            so.ApplyModifiedPropertiesWithoutUndo();

            PrefabUtility.SaveAsPrefabAsset(root, PrefabPath);
            AssetDatabase.SaveAssets();
            Debug.Log($"GUITAR_AR_SHEET_PREFAB_OK, grabbed through {string.Join(", ", children.Select(c => c.name))}");
            Object.DestroyImmediate(root);
        }

        static Material MaterialAt(string name, string shader, Color? colour)
        {
            string path = Folder + "Shaders/" + name + ".mat";
            var material = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (material == null) AssetDatabase.CreateAsset(material = new Material(Shader.Find(shader)), path);
            if (colour.HasValue) material.SetColor("_Color", colour.Value);
            EditorUtility.SetDirty(material);
            return material;
        }

        static void Block(Transform parent, string name, Material material, Vector3 at, Vector3 size)
        {
            GameObject block = GameObject.CreatePrimitive(PrimitiveType.Cube);
            block.name = name;
            Object.DestroyImmediate(block.GetComponent<Collider>());
            block.transform.SetParent(parent, false);
            block.transform.localPosition = at;
            block.transform.localScale = size;
            block.GetComponent<MeshRenderer>().sharedMaterial = material;
        }

        static void Collide(GameObject box, Vector3 centre, Vector3 size)
        {
            var collider = box.AddComponent<BoxCollider>();
            collider.center = centre;
            collider.size = size;
            collider.isTrigger = true;
        }

        static RectTransform MakeCanvas(Transform parent, string name, Vector2 metres, Vector3 at)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
            go.transform.SetParent(parent, false);
            go.GetComponent<Canvas>().renderMode = RenderMode.WorldSpace;
            go.GetComponent<CanvasScaler>().dynamicPixelsPerUnit = 2;
            var rect = go.GetComponent<RectTransform>();
            rect.sizeDelta = metres / 0.0005f;
            rect.localScale = Vector3.one * 0.0005f;
            rect.localPosition = at;
            return rect;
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
            TMP_Text text = MakeText(rect, "Label", 8, 6, width - 16, height - 12, 46);
            text.text = label;
            text.textWrappingMode = TextWrappingModes.NoWrap;
            text.overflowMode = TextOverflowModes.Ellipsis;
            text.enableAutoSizing = true;
            text.fontSizeMin = 36;
            text.fontSizeMax = 46;
            return button;
        }

        static TMP_Text MakeText(Transform parent, string name, float x, float y, float width, float height, float size)
        {
            var text = Place(parent, name, x, y, width, height).gameObject.AddComponent<TextMeshProUGUI>();
            text.fontSize = size;
            text.alignment = TextAlignmentOptions.Center;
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

        // ---- Pictures ----

        /// <summary>Command line entry point.</summary>
        public static void BuildAndRender()
        {
            Build();
            Render();
        }

        [MenuItem("Guitar AR/Modes/Render Sheet music previews")]
        public static void Render()
        {
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            Directory.CreateDirectory("Builds/Previews");
            var root = Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath));
            var page = root.GetComponentInChildren<SheetPageView>();
            var camera = new GameObject("Eye").AddComponent<Camera>();
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = new Color(0.45f, 0.42f, 0.38f);
            camera.nearClipPlane = 0.05f;
            camera.farClipPlane = 50;
            foreach (TMP_Text text in root.GetComponentsInChildren<TMP_Text>()) if (text.transform.parent.name == "Message") text.transform.parent.gameObject.SetActive(false);

            Func<string, float> ruler = page.MakeRuler();
            void Show(Song song, Part part, SheetView view, int number, string name, bool glasses = false)
            {
                var layout = new SheetLayout(song, part, view, ruler);
                page.Show(layout.Pages[Mathf.Min(number, layout.Pages.Count - 1)]);
                float scale = Mathf.Min(Width / layout.Width, PaperHeight / layout.Height);
                page.transform.localScale = Vector3.one * scale;
                page.transform.localPosition = new Vector3(-layout.Width * scale / 2, layout.Height * scale / 2, -0.0015f);
                if (glasses)
                {
                    // What the glasses show: 70 by 66 degrees, at roughly the sharpness of Quest 3.
                    camera.transform.position = new Vector3(0, 0.06f, -1.2f);
                    camera.fieldOfView = 66;
                    Save(camera, 1750, 1650, name);
                }
                else
                {
                    camera.transform.position = new Vector3(0, -0.04f, -1.2f);
                    camera.fieldOfView = 33;
                    Save(camera, 1900, 1240, name);
                }
                Debug.Log($"SHEET {name}: {layout.Lines.Count} lines on {layout.Pages.Count} pages");
            }

            var all = SongLibrary.List(SongShelf.Classics).Concat(SongLibrary.List(SongShelf.Exercises)).ToList();
            foreach (string title in new[] { "Greensleeves", "Fur Elise", "Minuet in G", "Reading rhythms", "Fingerpicking pattern", "Blues shuffle in A" })
            {
                Song song = all.First(e => e.Title == title).Load();
                Show(song, song.GuitarPart, SheetView.NotesAndTab, 0, "sheet-" + title.Replace(' ', '-').ToLowerInvariant());
            }
            Song silent = all.First(e => e.Title == "Silent Night").Load();
            Show(silent, silent.GuitarPart, SheetView.NotesAndTab, 0, "sheet-glasses", true);
            Song test = SheetSample.Make();
            for (int i = 0; i < 3; i++) Show(test, test.Parts[0], SheetView.NotesAndTab, i, "sheet-signs-" + (i + 1));
            Show(test, test.Parts[1], SheetView.Notes, 0, "sheet-piano");
            Show(test, test.Parts[2], SheetView.Notes, 0, "sheet-drums");
            Debug.Log("GUITAR_AR_SHEET_PREVIEW_OK");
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

    /// <summary>A made-up song with most of the signs that files can contain, to look at how they are drawn.</summary>
    static class SheetSample
    {
        const int Q = Song.TicksPerQuarter;

        public static Song Make()
        {
            var song = new Song { Title = "All the signs", Composer = "Test", Format = SongFormat.GuitarPro };
            song.Tempos.Add(new TempoChange(0, 96));
            for (int i = 0; i < 12; i++)
                song.Measures.Add(new Measure { Start = i * Q * 4, Length = Q * 4, Fifths = i < 4 ? 2 : i < 8 ? -3 : 0 });
            song.Measures[0].Section = "Intro";
            song.Measures[1].RepeatStart = true;
            song.Measures[2].Endings = 1;
            song.Measures[2].RepeatPlays = 2;
            song.Measures[3].Endings = 2;
            song.Measures[4].Marks = MeasureMarks.Segno;
            song.Measures[6].Marks = MeasureMarks.ToCoda;
            song.Measures[7].Jump = Jump.DalSegno;
            song.Measures[8].Marks = MeasureMarks.Coda;
            song.Measures[8].Swing = Swing.Eighths;

            var guitar = new Part { Name = "Guitar", Program = 25, WrittenTranspose = 12 };
            guitar.Tuning.AddRange(FretFinder.StandardTuning);
            guitar.Clefs.Add(new ClefChange());
            Note N(Part part, double at, double length, int line, int fret, NoteValue value, Technique technique = 0, int voice = 1)
            {
                var note = new Note
                {
                    Start = (int)Math.Round(at * Q), Duration = (int)Math.Round(length * Q), String = line, Fret = fret, Pitch = FretFinder.StandardTuning[line - 1] + fret,
                    Value = value, Techniques = technique, Voice = voice
                };
                part.Notes.Add(note);
                return note;
            }
            NoteValue half = new NoteValue(2), quarter = new NoteValue(4), eighth = new NoteValue(8), sixteenth = new NoteValue(16), triplet = new NoteValue(8, 0, 3, 2);
            // 1: hammer, pull, slide, bend, vibrato
            N(guitar, 0, 0.5, 2, 5, eighth, Technique.HammerOrPullToNext); N(guitar, 0.5, 0.5, 2, 7, eighth, Technique.HammerOrPullToNext);
            N(guitar, 1, 0.5, 2, 5, eighth, Technique.SlideToNext); N(guitar, 1.5, 0.5, 2, 8, eighth);
            N(guitar, 2, 1, 3, 7, quarter).Bend = new List<BendPoint> { new BendPoint(0, 0), new BendPoint(1, 2) };
            N(guitar, 3, 1, 3, 5, quarter, Technique.Vibrato);
            // 2: sixteenths, triplets, palm mutes
            for (int i = 0; i < 4; i++) N(guitar, 4 + i * 0.25, 0.25, 6, i, sixteenth, Technique.PalmMute);
            for (int i = 0; i < 3; i++) N(guitar, 5 + i / 3.0, 1 / 3.0, 4, 2 + i, triplet);
            N(guitar, 6, 0.75, 1, 12, new NoteValue(8, 1), Technique.Accent); N(guitar, 6.75, 0.25, 1, 15, sixteenth, Technique.Staccato);
            guitar.Rests.Add(new Rest { Start = 7 * Q, Duration = Q / 2, Value = eighth });
            N(guitar, 7.5, 0.25, 1, 3, sixteenth); guitar.Rests.Add(new Rest { Start = (int)(7.75 * Q), Duration = Q / 4, Value = sixteenth });
            // 3: strummed chords and a tie into 4
            foreach (var (line, fret) in new[] { (6, 3), (5, 2), (4, 0), (3, 0), (2, 0), (1, 3) }) N(guitar, 8, 2, line, fret, half, Technique.StrumDown);
            foreach (var (line, fret) in new[] { (5, 3), (4, 2), (3, 0), (2, 1), (1, 0) }) N(guitar, 10, 2, line, fret, half, Technique.StrumUp);
            foreach (var (line, fret) in new[] { (5, 3), (4, 2), (3, 0), (2, 1), (1, 0) }) N(guitar, 12, 2, line, fret, half).TiedFromPrevious = true;
            N(guitar, 14, 1, 3, 0, quarter, Technique.Dead); N(guitar, 15, 1, 3, 2, quarter, Technique.Ghost);
            // 5: two voices. 6: seconds and accidentals. 7: grace note, harmonic, tap. 8: long triplets.
            for (int i = 0; i < 8; i++) N(guitar, 16 + i * 0.5, 0.5, i % 2 == 0 ? 1 : 2, i % 4, eighth);
            N(guitar, 16, 2, 5, 3, half, 0, 2); N(guitar, 18, 2, 6, 3, half, 0, 2);
            foreach (var (line, fret) in new[] { (4, 4), (3, 1), (2, 0), (1, 2) }) N(guitar, 20, 2, line, fret, half);
            foreach (var (line, fret) in new[] { (3, 6), (2, 3), (1, 4) }) N(guitar, 22, 2, line, fret, half);
            var grace = N(guitar, 24, 0, 2, 3, eighth, Technique.SlideToNext); grace.IsGrace = true;
            N(guitar, 24, 1, 2, 5, quarter); N(guitar, 25, 1, 1, 12, quarter, Technique.Harmonic); N(guitar, 26, 1, 1, 17, quarter, Technique.Tapped); N(guitar, 27, 1, 1, 5, quarter, Technique.Trill);
            for (int i = 0; i < 3; i++) N(guitar, 28 + i * 2 / 3.0, 2 / 3.0, 3, 2 + i * 2, new NoteValue(4, 0, 3, 2));
            guitar.Rests.Add(new Rest { Start = 30 * Q, Duration = Q, Value = quarter }); guitar.Rests.Add(new Rest { Start = 31 * Q, Duration = Q, Value = quarter });
            // 9 to 12: a whole note, an empty bar, thirty-seconds
            N(guitar, 32, 4, 6, 0, new NoteValue(1)); 
            for (int i = 0; i < 8; i++) N(guitar, 40 + i * 0.125, 0.125, 1, i, new NoteValue(32), Technique.LetRing);
            N(guitar, 41, 3, 2, 3, new NoteValue(2, 1));
            foreach (var (at, name) in new[] { (0, "Bm7"), (8, "G"), (10, "Cadd9"), (20, "F#m7b5"), (22, "C#dim") }) guitar.Chords.Add(new ChordMark { Tick = at * Q, Name = name });
            string[] words = { "Some", "words", "to", "sing", "a", "long" };
            for (int i = 0; i < words.Length; i++) guitar.Lyrics.Add(new Lyric { Tick = (16 + i / 2) * Q + i % 2 * Q / 2, Text = words[i], Hyphen = i == 4 });
            song.Parts.Add(guitar);

            var piano = new Part { Name = "Piano", Staves = 2 };
            piano.Clefs.Add(new ClefChange()); piano.Clefs.Add(new ClefChange { Staff = 2, Sign = 'F', Line = 4 });
            for (int i = 0; i < 48; i++)
            {
                piano.Notes.Add(new Note { Start = i * Q, Duration = Q, Pitch = 60 + i * 5 % 17, Value = quarter });
                if (i % 2 == 0) piano.Notes.Add(new Note { Start = i * Q, Duration = Q * 2, Pitch = 41 + i % 12, Value = half, Staff = 2 });
            }
            song.Parts.Add(piano);

            var drums = new Part { Name = "Drums", IsPercussion = true };
            for (int i = 0; i < 96; i++)
            {
                drums.Notes.Add(new Note { Start = i * Q / 2, Duration = Q / 2, Pitch = i % 16 == 0 ? 49 : 42, Value = eighth });
                if (i % 2 == 0) drums.Notes.Add(new Note { Start = i * Q / 2, Duration = Q, Pitch = i % 4 == 0 ? 36 : 38, Value = quarter, Voice = 2 });
            }
            song.Parts.Add(drums);
            return song;
        }
    }
}
