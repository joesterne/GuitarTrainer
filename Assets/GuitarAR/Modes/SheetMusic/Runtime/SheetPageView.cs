using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.TextCore;

namespace GuitarAR.Modes.SheetMusic
{
    /// <summary>
    /// Shows one page of <see cref="Ink"/>. The whole page is one mesh for the shapes and one for the
    /// letters, however many notes it has, because separate text objects would slow the headset down.
    /// Its origin is the page's top left corner, and one unit is a staff space.
    /// </summary>
    sealed class SheetPageView : MonoBehaviour
    {
        [SerializeField] Material inkMaterial, textMaterial;
        [SerializeField] TMP_FontAsset font;
        [SerializeField] Color ink = new Color(0.07f, 0.07f, 0.09f), paper = new Color(0.90f, 0.88f, 0.82f),
            faint = new Color(0.45f, 0.45f, 0.48f), accent = new Color(0.05f, 0.27f, 0.45f);

        Mesh _mesh, _cursorMesh;
        Transform _cursor;
        readonly List<Material> _materials = new List<Material>();

        public TMP_FontAsset Font => font;

        void OnDestroy()
        {
            Discard(_mesh);
            Discard(_cursorMesh);
            foreach (Material material in _materials) Discard(material);
        }

        static void Discard(Object thing)
        {
            if (Application.isPlaying) Destroy(thing);
            else DestroyImmediate(thing);
        }

        public void Show(Ink page)
        {
            if (_mesh == null)
            {
                _mesh = new Mesh { name = "Sheet music page", indexFormat = IndexFormat.UInt32 };
                gameObject.AddComponent<MeshFilter>().sharedMesh = _mesh;
                var created = gameObject.AddComponent<MeshRenderer>();
                created.shadowCastingMode = ShadowCastingMode.Off;
                created.receiveShadows = false;
            }
            _mesh.Clear();
            GetComponent<MeshRenderer>().enabled = page != null;
            if (page == null) return;

            var corners = new List<Vector3>(page.Points.Count);
            var uvs = new List<Vector3>(page.Points.Count);
            var colours = new List<Color>(page.Points.Count);
            for (int i = 0; i < page.Points.Count; i++)
            {
                corners.Add(page.Points[i]);
                uvs.Add(page.Edges[i]);
                colours.Add(ColourOf(page.Tones[i]));
            }
            var letters = new Dictionary<Texture, List<int>>();
            foreach (InkText text in page.Texts) AddText(text, corners, uvs, colours, letters);

            _mesh.SetVertices(corners);
            _mesh.SetUVs(0, uvs);
            _mesh.SetColors(colours);
            _mesh.subMeshCount = 1 + letters.Count;
            _mesh.SetTriangles(page.Triangles, 0);

            var materials = new List<Material> { inkMaterial };
            int part = 1;
            foreach (var pair in letters)
            {
                _mesh.SetTriangles(pair.Value, part);
                if (_materials.Count < part) _materials.Add(new Material(textMaterial));
                _materials[part - 1].mainTexture = pair.Key;
                materials.Add(_materials[part - 1]);
                part++;
            }
            GetComponent<MeshRenderer>().sharedMaterials = materials.ToArray();
            _mesh.RecalculateBounds();
        }

        /// <summary>A see-through bar across a line of music, to show where a song is.</summary>
        public void ShowCursor(float x, float top, float bottom)
        {
            if (_cursor == null)
            {
                _cursor = new GameObject("Cursor").transform;
                _cursor.SetParent(transform, false);
                Color colour = new Color(0.10f, 0.45f, 0.95f).linear;
                colour.a = 0.4f;
                _cursorMesh = new Mesh
                {
                    name = "Sheet music cursor",
                    vertices = new[] { new Vector3(-0.5f, 0), new Vector3(-0.5f, 1), new Vector3(0.5f, 1), new Vector3(0.5f, 0) },
                    uv = new Vector2[4], colors = new[] { colour, colour, colour, colour }, triangles = new[] { 0, 1, 2, 0, 2, 3 }
                };
                _cursor.gameObject.AddComponent<MeshFilter>().sharedMesh = _cursorMesh;
                var created = _cursor.gameObject.AddComponent<MeshRenderer>();
                created.sharedMaterial = inkMaterial;
                created.shadowCastingMode = ShadowCastingMode.Off;
                created.receiveShadows = false;
            }
            _cursor.gameObject.SetActive(true);
            _cursor.localPosition = new Vector3(x, bottom, 0);
            _cursor.localScale = new Vector3(1.3f, top - bottom, 1);
        }

        public void HideCursor()
        {
            if (_cursor != null) _cursor.gameObject.SetActive(false);
        }

        /// <summary>Mesh colours are not converted by Unity, unlike those of a material.</summary>
        Color ColourOf(Tone tone) => (tone == Tone.Paper ? paper : tone == Tone.Faint ? faint : tone == Tone.Accent ? accent : ink).linear;

        void AddText(InkText text, List<Vector3> corners, List<Vector3> uvs, List<Color> colours, Dictionary<Texture, List<int>> letters)
        {
            float spread = text.Bold ? 1.06f : 1, width = 0;
            var glyphs = new List<(Glyph glyph, TMP_FontAsset font, float scale)>();
            foreach (char c in text.Text)
            {
                if (!Find(c, out Glyph glyph, out TMP_FontAsset from)) continue;
                float scale = text.Size / from.faceInfo.pointSize * from.faceInfo.scale * glyph.scale;
                glyphs.Add((glyph, from, scale));
                width += glyph.metrics.horizontalAdvance * scale * spread;
            }

            float x = text.At.x - width * text.Align;
            Color colour = ColourOf(text.Tone);
            foreach (var (glyph, from, scale) in glyphs)
            {
                GlyphMetrics m = glyph.metrics;
                GlyphRect r = glyph.glyphRect;
                if (r.width > 0 && r.height > 0)
                {
                    Texture atlas = from.atlasTextures[glyph.atlasIndex];
                    if (!letters.TryGetValue(atlas, out List<int> triangles)) letters[atlas] = triangles = new List<int>();
                    // The field reaches a little beyond the letter, which leaves room for soft and bold edges.
                    float pad = Mathf.Min(4, from.atlasPadding);
                    float left = x + (m.horizontalBearingX - pad) * scale, right = left + (m.width + pad * 2) * scale;
                    float top = text.At.y + (m.horizontalBearingY + pad) * scale, bottom = top - (m.height + pad * 2) * scale;
                    float u0 = (r.x - pad) / atlas.width, u1 = (r.x + r.width + pad) / atlas.width;
                    float v0 = (r.y - pad) / atlas.height, v1 = (r.y + r.height + pad) / atlas.height;
                    float bold = text.Bold ? 0.09f : 0.02f;
                    int first = corners.Count;
                    corners.Add(new Vector3(left, bottom)); uvs.Add(new Vector3(u0, v0, bold));
                    corners.Add(new Vector3(left, top)); uvs.Add(new Vector3(u0, v1, bold));
                    corners.Add(new Vector3(right, top)); uvs.Add(new Vector3(u1, v1, bold));
                    corners.Add(new Vector3(right, bottom)); uvs.Add(new Vector3(u1, v0, bold));
                    for (int i = 0; i < 4; i++) colours.Add(colour);
                    triangles.AddRange(new[] { first, first + 1, first + 2, first, first + 2, first + 3 });
                }
                x += m.horizontalAdvance * scale * spread;
            }
        }

        bool Find(char c, out Glyph glyph, out TMP_FontAsset from)
        {
            glyph = null;
            from = font;
            // Song files can hold any language. Letters that no font has are left out.
            if (!font.HasCharacter(c, true, true)) return false;
            TMP_Character found = TMP_FontAssetUtilities.GetCharacterFromFontAsset(c, font, true, FontStyles.Normal, FontWeight.Regular, out _);
            if (found == null) return false;
            glyph = found.glyph;
            from = found.textAsset as TMP_FontAsset ?? font;
            return glyph != null;
        }

        /// <summary>
        /// A ruler for the layout. It holds a copy of the letter widths, so that it can be used on another thread.
        /// </summary>
        public System.Func<string, float> MakeRuler()
        {
            var widths = new Dictionary<char, float>();
            float scale = font.faceInfo.scale / font.faceInfo.pointSize;
            foreach (var pair in font.characterLookupTable)
                if (pair.Key < 0x10000 && pair.Value?.glyph != null) widths[(char)pair.Key] = pair.Value.glyph.metrics.horizontalAdvance * scale;
            return text =>
            {
                float width = 0;
                foreach (char c in text) width += widths.TryGetValue(c, out float w) ? w : c > 0x2E80 ? 1 : 0.6f;
                return width;
            };
        }
    }
}
