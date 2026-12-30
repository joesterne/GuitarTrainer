#if UNITY_EDITOR
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace GuitarAR.Modes.FretOverlay
{
    /// <summary>
    /// A guitar that stands in for the real one in the editor's demo and preview pictures.
    /// It is left out of headset builds, where it would cover the player's own guitar.
    ///
    /// Built in neck space (see <see cref="GuitarNeckShape"/>), so every fret and string is exactly where notes are drawn.
    /// Everything is laid out right-handed, and mirrored at the end for a left-handed guitar.
    /// </summary>
    public sealed partial class VirtualGuitar
    {
        const string MaterialPath = "Assets/GuitarAR/Modes/FretOverlay/Shaders/VirtualGuitar.mat";

        // Which surface the shader draws.
        const int Plain = 0, Spruce = 1, Rosewood = 2, Mahogany = 3, Metal = 4, Wound = 5, Burst = 6, Maple = 7;

        const float BoardThickness = 0.006f, FretHeight = 0.0011f, StringAtNut = 0.0019f, StringAtBridge = 0.007f;

        static readonly Color Cream = new Color(0.93f, 0.87f, 0.72f), Pearl = new Color(0.90f, 0.93f, 0.92f), Bone = new Color(0.95f, 0.92f, 0.84f);

        /// <summary>Half of the body's outline, from the neck to the tail: distance along the guitar, then half the width.</summary>
        static readonly Vector2[] HalfBody =
        {
            new Vector2(0f, 0f), new Vector2(0.001f, 0.045f), new Vector2(0.014f, 0.095f), new Vector2(0.048f, 0.132f), new Vector2(0.092f, 0.144f),
            new Vector2(0.142f, 0.137f), new Vector2(0.185f, 0.125f), new Vector2(0.222f, 0.121f), new Vector2(0.262f, 0.131f),
            new Vector2(0.315f, 0.162f), new Vector2(0.368f, 0.189f), new Vector2(0.415f, 0.196f), new Vector2(0.458f, 0.176f),
            new Vector2(0.488f, 0.130f), new Vector2(0.502f, 0.067f), new Vector2(0.505f, 0f)
        };

        static readonly Vector2[] HalfHeadstock =
        {
            new Vector2(0f, 0.0215f), new Vector2(0.012f, 0.0235f), new Vector2(0.026f, 0.031f), new Vector2(0.040f, 0.0345f),
            new Vector2(0.090f, 0.0355f), new Vector2(0.150f, 0.0370f), new Vector2(0.166f, 0.0350f), new Vector2(0.174f, 0.022f), new Vector2(0.171f, 0f)
        };

        readonly GuitarKind _kind;
        readonly GuitarNeckShape _shape;
        readonly bool _mirror;
        readonly float _size, _joint, _boardEnd;
        readonly float _top;    // Height of the body's face, below the fretboard's
        readonly List<Vector3> _positions = new List<Vector3>(), _normals = new List<Vector3>();
        readonly List<Color> _colors = new List<Color>();
        readonly List<Vector2> _surfaces = new List<Vector2>();
        readonly List<int> _triangles = new List<int>();

        // What is being drawn at the moment.
        Color _color;
        Vector2 _surface;
        Pose _frame = Pose.identity;

        bool IsElectric => _kind is GuitarKind.DoubleCutElectric or GuitarKind.SingleCutElectric;
        bool IsClassical => _kind == GuitarKind.Classical;

        VirtualGuitar(GuitarKind kind, GuitarNeckShape shape)
        {
            _kind = kind;
            _mirror = shape.LeftHanded;
            shape.LeftHanded = false;
            _shape = shape;
            _size = shape.ScaleLength / GuitarStyle.Get((int)kind).Neck(false).ScaleLength;
            _joint = shape.FretDistance(IsClassical ? 12 : IsElectric ? 16 : 14);
            _top = kind == GuitarKind.SingleCutElectric ? -0.012f : IsElectric ? -0.010f : -BoardThickness;
            _boardEnd = shape.FretDistance(shape.FretCount) + 0.003f;
        }

        /// <summary>Adds a guitar whose nut is at the parent's origin, as <see cref="FretboardView"/> expects.</summary>
        public static GameObject Create(GuitarKind kind, GuitarNeckShape shape, Transform parent)
        {
            var guitar = new VirtualGuitar(kind, shape);
            var go = new GameObject("Virtual guitar", typeof(MeshFilter), typeof(MeshRenderer));
            go.transform.SetParent(parent, false);
            go.GetComponent<MeshFilter>().sharedMesh = guitar.BuildMesh();
            var renderer = go.GetComponent<MeshRenderer>();
            renderer.sharedMaterial = AssetDatabase.LoadAssetAtPath<Material>(MaterialPath);
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            var block = new MaterialPropertyBlock();
            block.SetVector("_Strings", new Vector4(shape.StringSpreadAtNut, shape.StringSpreadAtBridge, shape.ScaleLength, shape.StringCount - 1));
            block.SetVector("_Board", new Vector4(guitar.BoardHalf(0f), guitar.BoardHalf(guitar._boardEnd), guitar._boardEnd, -guitar._top));
            block.SetVector("_Hole", new Vector4(0f, guitar.HoleAt, guitar.HoleRadius, guitar.IsClassical ? 1f : 0f));
            block.SetVector("_Bridge", guitar.IsElectric
                ? new Vector4(shape.ScaleLength + 0.006f, 0.040f * guitar._size, 0.010f, 0.008f)
                : new Vector4(shape.ScaleLength + 0.004f, (guitar.IsClassical ? 0.092f : 0.078f) * guitar._size, 0.015f, 0.008f));
            renderer.SetPropertyBlock(block);
            return go;
        }

        public static void Remove(GameObject guitar)
        {
            if (guitar == null) return;
            Mesh mesh = guitar.GetComponent<MeshFilter>().sharedMesh;
            if (Application.isPlaying)
            {
                Object.Destroy(mesh);
                Object.Destroy(guitar);
            }
            else
            {
                Object.DestroyImmediate(mesh);
                Object.DestroyImmediate(guitar);
            }
        }

        float HoleAt => _joint + (IsClassical ? 0.158f : 0.163f) * _size;
        float HoleRadius => (IsClassical ? 0.0425f : 0.050f) * _size;
        bool BoundBoard => _kind is GuitarKind.Acoustic or GuitarKind.SingleCutElectric;
        float BoardHalf(float z) => Mathf.Lerp(_shape.StringSpreadAtNut, _shape.StringSpreadAtBridge, z / _shape.ScaleLength) * 0.5f + 0.0038f;

        Mesh BuildMesh()
        {
            Neck();
            Fretboard();
            if (IsElectric)
            {
                SolidBody();
                if (_kind == GuitarKind.DoubleCutElectric) DoubleCutParts();
                else SingleCutParts();
            }
            else
            {
                HollowBody();
                Bridge();
            }
            if (_kind == GuitarKind.DoubleCutElectric) SixInLineHeadstock();
            else Headstock();
            Strings();

            var mesh = new Mesh { name = "Virtual guitar", hideFlags = HideFlags.DontSave, indexFormat = IndexFormat.UInt32 };
            mesh.SetVertices(_positions);
            mesh.SetNormals(_normals);
            mesh.SetColors(_colors);
            mesh.SetUVs(0, _surfaces);
            mesh.SetTriangles(_triangles, 0);
            return mesh;
        }

        void HollowBody()
        {
            float top = _top, depth = IsClassical ? 0.095f : 0.102f;
            const float binding = 0.0055f;
            int sides = IsClassical ? Rosewood : Mahogany;
            Color trim = IsClassical ? new Color(0.24f, 0.11f, 0.07f) : Cream;
            List<Vector2> outline = Outline(IsClassical ? HalfClassicalBody : HalfBody, 9, _size);
            _frame = new Pose(new Vector3(0f, 0f, _joint), Quaternion.identity);
            var middle = new Vector2(0f, 0.23f * _size);

            Use(Spruce, IsClassical ? new Color(1f, 0.86f, 0.72f) : Color.white, 0.8f);
            Fill(outline, middle, 0.0030f, top, Vector3.up);
            Use(Plain, trim, 0.8f);
            Edge(outline, 0.0030f, top, 1f, 0.0012f, top, 1f);
            Edge(outline, 0.0012f, top, 1f, 0f, top - 0.0012f, 0f);
            Edge(outline, 0f, top - 0.0012f, 0f, 0f, top - binding, 0f);
            Use(sides, Color.white, 0.8f);
            Edge(outline, 0f, top - binding, 0f, 0f, top - depth + binding, 0f);
            Use(Plain, trim, 0.8f);
            Edge(outline, 0f, top - depth + binding, 0f, 0f, top - depth + 0.0012f, 0f);
            Edge(outline, 0f, top - depth + 0.0012f, 0f, 0.0012f, top - depth, -1f);
            Use(sides, Color.white, 0.8f);
            Fill(outline, middle, 0.0012f, top - depth, Vector3.down);
            _frame = Pose.identity;
            if (IsClassical) return;

            // Pickguard: hugs the sound hole on the side of the thin strings, widest towards the bridge.
            _frame = Pose.identity;
            Use(Plain, new Color(0.13f, 0.045f, 0.025f), 1f);
            const int steps = 40;
            float raised = top + 0.0006f;
            float ringRadius = 0.0645f * _size;
            Vector3 previousIn = default, previousOut = default;
            for (int i = 0; i <= steps; i++)
            {
                float t = i / (float)steps, angle = Mathf.Lerp(104f, 222f, t) * Mathf.Deg2Rad;
                float width = 0.054f * _size * Mathf.Pow(Mathf.Max(0f, Mathf.Sin(Mathf.PI * Mathf.Pow(t, 0.72f))), 0.62f);
                var direction = new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle));
                var hole = new Vector3(0f, raised, HoleAt);
                Vector3 inside = hole + direction * ringRadius, outside = hole + direction * (ringRadius + width);
                if (i > 0) Quad(previousIn, previousOut, outside, inside, Vector3.up);
                previousIn = inside;
                previousOut = outside;
            }

            Use(Plain, new Color(0.05f, 0.05f, 0.05f), 0.8f);
            Ball(new Vector3(0f, top - depth * 0.5f, _joint + 0.509f * _size), new Vector3(0.007f, 0.007f, 0.007f));
        }

        void Neck()
        {
            // A rounded back that deepens into the heel where it meets the body.
            Use(_kind == GuitarKind.DoubleCutElectric ? Maple : Mahogany, Color.white, 0.35f);
            // An electric's neck runs on into the body, as far as the fretboard does.
            float neckEnd = IsElectric ? _boardEnd : _joint + 0.002f;
            const int around = 20, along = 44;
            var points = new Vector3[along + 1, around + 1];
            for (int i = 0; i <= along; i++)
            {
                float z = Mathf.Lerp(-0.006f, neckEnd, i / (float)along);
                float heel = IsElectric ? 0f : Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(_joint - 0.055f, _joint, z));
                float deep = Mathf.Lerp(0.0145f, 0.0175f, z / _joint) + heel * 0.070f;
                for (int j = 0; j <= around; j++)
                {
                    float a = Mathf.PI * j / around, c = Mathf.Cos(a), s = Mathf.Max(0f, Mathf.Sin(a));
                    float across = Mathf.Sign(c) * Mathf.Pow(Mathf.Abs(c), 0.85f) * BoardHalf(Mathf.Max(z, 0f));
                    points[i, j] = new Vector3(across * (1f - heel * 0.35f * s), -BoardThickness - deep * Mathf.Pow(s, 0.85f), z);
                }
            }
            Smooth(points, Vector3.down);
        }

        void Fretboard()
        {
            const int along = 24;
            for (int i = 0; i < along; i++)
            {
                float z0 = _boardEnd * i / along, z1 = _boardEnd * (i + 1) / along, w0 = BoardHalf(z0), w1 = BoardHalf(z1);
                Use(Rosewood, Color.white, 0.25f);
                Quad(new Vector3(-w0, 0f, z0), new Vector3(w0, 0f, z0), new Vector3(w1, 0f, z1), new Vector3(-w1, 0f, z1), Vector3.up);
                if (BoundBoard) Use(Plain, Cream, 0.6f);
                foreach (int side in new[] { -1, 1 })
                    Quad(new Vector3(side * w0, 0f, z0), new Vector3(side * w1, 0f, z1), new Vector3(side * w1, -BoardThickness, z1),
                        new Vector3(side * w0, -BoardThickness, z0), Vector3.right * side);
            }
            float end = BoardHalf(_boardEnd);
            Use(Rosewood, Color.white, 0.25f);
            Quad(new Vector3(-end, 0f, _boardEnd), new Vector3(end, 0f, _boardEnd), new Vector3(end, -BoardThickness, _boardEnd),
                new Vector3(-end, -BoardThickness, _boardEnd), Vector3.forward);

            for (int fret = 1; fret <= _shape.FretCount; fret++)
            {
                float z = _shape.FretDistance(fret), half = BoardHalf(z);
                Use(Metal, new Color(0.86f, 0.85f, 0.82f), 1f);
                const int around = 6;
                for (int j = 0; j < around; j++)
                {
                    float a = Mathf.PI * j / around, b = Mathf.PI * (j + 1) / around;
                    Vector3 na = new Vector3(0f, Mathf.Sin(a), Mathf.Cos(a)), nb = new Vector3(0f, Mathf.Sin(b), Mathf.Cos(b));
                    Vector3 pa = new Vector3(0f, na.y * FretHeight, z + na.z * 0.0012f), pb = new Vector3(0f, nb.y * FretHeight, z + nb.z * 0.0012f);
                    Vector3 side = Vector3.right * (half - 0.0004f);
                    Quad(pa - side, pa + side, pb + side, pb - side, na, na, nb, nb);
                }

                int inOctave = fret % 12;
                bool octave = inOctave == 0;
                if (IsClassical && inOctave == 3) continue;
                if (!octave && inOctave != 3 && inOctave != 5 && inOctave != 7 && inOctave != 9) continue;
                float middle = (_shape.FretDistance(fret - 1) + z) * 0.5f, spread = octave ? half * 0.52f : 0f;
                if (_kind == GuitarKind.SingleCutElectric) BlockInlay(fret);
                else if (!IsClassical)
                foreach (float x in octave ? new[] { -spread, spread } : new[] { 0f })
                {
                    Use(Plain, Pearl, 1f);
                    Disc(new Vector3(x, 0.00015f, middle), 0.0030f, Vector3.up);
                }
                // The dots a player actually sees, on the edge that faces up.
                Use(Plain, BoundBoard ? new Color(0.08f, 0.06f, 0.05f) : Pearl, 0.5f);
                float edge = BoardHalf(middle) + 0.00015f;
                foreach (float shift in octave ? new[] { -0.004f, 0.004f } : new[] { 0f })
                    Disc(new Vector3(edge, -0.0028f, middle + shift), 0.0011f, Vector3.right);
            }

            Use(Plain, Bone, 0.6f);
            Box(new Vector3(0f, -0.0024f, -0.0025f), new Vector3(BoardHalf(0f), 0.0040f, 0.0025f));
        }

        void Bridge()
        {
            float top = _top;
            float at = _shape.ScaleLength;
            var half = new[]
            {
                new Vector2(-0.015f, 0f), new Vector2(-0.015f, 0.034f), new Vector2(-0.012f, 0.044f), new Vector2(-0.010f, 0.070f), new Vector2(-0.007f, 0.077f),
                new Vector2(0.007f, 0.077f), new Vector2(0.010f, 0.070f), new Vector2(0.014f, 0.044f), new Vector2(0.017f, 0.034f), new Vector2(0.017f, 0f)
            };
            if (IsClassical)
                half = new[]
                {
                    new Vector2(-0.014f, 0f), new Vector2(-0.014f, 0.040f), new Vector2(-0.013f, 0.060f), new Vector2(-0.013f, 0.091f),
                    new Vector2(0.013f, 0.091f), new Vector2(0.013f, 0.060f), new Vector2(0.014f, 0.040f), new Vector2(0.014f, 0f)
                };
            List<Vector2> outline = Outline(half, 5, _size);
            _frame = new Pose(new Vector3(0f, 0f, at + 0.004f), Quaternion.identity);
            Use(Rosewood, Color.white, 0.45f);
            Edge(outline, 0f, top, 0f, 0f, top + 0.0055f, 0f);
            Edge(outline, 0f, top + 0.0055f, 0f, 0.0025f, top + 0.0080f, 1f);
            Fill(outline, Vector2.zero, 0.0025f, top + 0.0080f, Vector3.up);
            _frame = Pose.identity;
            Use(Plain, Bone, 0.6f);
            float saddleTop = StringAtBridge - 0.0002f, saddleFoot = top + 0.007f;
            Box(new Vector3(0f, (saddleTop + saddleFoot) * 0.5f, at), new Vector3(0.037f * _size, (saddleTop - saddleFoot) * 0.5f, 0.0014f));
            if (IsClassical)
            {
                // The block that the strings are tied around.
                Box(new Vector3(0f, top + 0.0088f, at + 0.0125f), new Vector3(0.040f * _size, 0.0012f, 0.0042f));
                return;
            }
            for (int s = 1; s <= _shape.StringCount; s++)
            {
                Use(Plain, Bone, 0.8f);
                Ball(new Vector3(StringX(s, 1f), top + 0.0088f, at + 0.0125f), new Vector3(0.0030f, 0.0022f, 0.0030f));
                Use(Plain, new Color(0.05f, 0.05f, 0.05f), 0.8f);
                Disc(new Vector3(StringX(s, 1f), top + 0.0112f, at + 0.0125f), 0.0010f, Vector3.up);
            }
        }

        // Leans back behind the nut. In its frame, +Y is out of the face and -Z is away from the body.
        static readonly Pose HeadstockFrame = new Pose(new Vector3(0f, -0.0035f, -0.004f), Quaternion.Euler(-14f, 0f, 0f));

        void Headstock()
        {
            _frame = HeadstockFrame;
            List<Vector2> outline = Outline(IsClassical ? HalfClassicalHeadstock : HalfHeadstock, 6, 1f);
            for (int i = 0; i < outline.Count; i++) outline[i] = new Vector2(outline[i].x, -outline[i].y);
            if (_kind == GuitarKind.SingleCutElectric) Use(Plain, new Color(0.035f, 0.033f, 0.035f), 1f);
            else Use(Rosewood, Color.white, 0.9f);
            Fill(outline, new Vector2(0f, -0.09f), 0.0022f, 0f, Vector3.up);
            Use(Plain, IsClassical ? new Color(0.24f, 0.11f, 0.07f) : Cream, 0.8f);
            Edge(outline, 0.0022f, 0f, 1f, 0.0006f, 0f, 1f);
            Edge(outline, 0.0006f, 0f, 1f, 0f, -0.0008f, 0f);
            Edge(outline, 0f, -0.0008f, 0f, 0f, -0.0025f, 0f);
            Use(Mahogany, Color.white, 0.6f);
            Edge(outline, 0f, -0.0025f, 0f, 0f, -0.0150f, 0f);
            Fill(outline, new Vector2(0f, -0.09f), 0f, -0.0150f, Vector3.down);
            if (IsClassical)
            {
                Rollers();
                _frame = Pose.identity;
                return;
            }

            for (int s = 1; s <= _shape.StringCount; s++)
            {
                Vector3 post = Post(s);
                float side = Mathf.Sign(post.x);
                Use(Metal, new Color(0.90f, 0.89f, 0.87f), 1f);
                Rod(post, post + Vector3.up * 0.0016f, 0.0058f);
                Rod(post, post + Vector3.up * 0.0135f, 0.0030f);
                var gear = new Vector3(side * 0.030f, -0.0105f, post.z);
                Rod(gear, new Vector3(side * 0.0500f, gear.y, gear.z), 0.0022f);
                Rod(new Vector3(side * 0.0475f, gear.y, gear.z), new Vector3(side * 0.0500f, gear.y, gear.z), 0.0036f);
                Ball(new Vector3(side * 0.0570f, gear.y, gear.z), new Vector3(0.0085f, 0.0040f, 0.0098f));
            }
            _frame = Pose.identity;
        }

        /// <summary>Tuning post in the headstock's frame. On each side, the outer string takes the post nearest the nut.</summary>
        Vector3 Post(int s)
        {
            if (_kind == GuitarKind.DoubleCutElectric)
            {
                float t = (_shape.StringCount - s) / (_shape.StringCount - 1f);
                return new Vector3(Mathf.Lerp(0.0215f, -0.0040f, t), 0f, -Mathf.Lerp(0.040f, 0.163f, t));
            }
            int perSide = (_shape.StringCount + 1) / 2;
            bool thin = s <= _shape.StringCount / 2;
            int row = thin ? s - 1 : _shape.StringCount - s;
            float side = thin ? -1f : 1f;
            return new Vector3(side * 0.0215f, 0f, -Mathf.Lerp(0.046f, 0.134f, perSide < 2 ? 0f : row / (perSide - 1f)));
        }

        /// <summary>A string's place across the neck, at a share of the way from nut to bridge.</summary>
        float StringX(int s, float along)
        {
            float across = _shape.StringCount < 2 ? 0f : (s - 1) / (_shape.StringCount - 1f) - 0.5f;
            return across * Mathf.Lerp(_shape.StringSpreadAtNut, _shape.StringSpreadAtBridge, along);
        }

        Pose HeadFrame => _kind == GuitarKind.DoubleCutElectric ? FlatHeadstockFrame : HeadstockFrame;

        void Strings()
        {
            // Common sets, thinnest first, as radii.
            float[] radii = IsClassical ? new[] { 0.00036f, 0.00041f, 0.00051f, 0.00037f, 0.00045f, 0.00055f }
                : IsElectric ? new[] { 0.00013f, 0.00017f, 0.00022f, 0.00033f, 0.00046f, 0.00058f }
                : new[] { 0.00015f, 0.00020f, 0.00031f, 0.00041f, 0.00053f, 0.00067f };
            int plain = IsClassical || IsElectric ? 3 : 2;
            float at = _shape.ScaleLength;
            for (int s = 1; s <= _shape.StringCount; s++)
            {
                float radius = radii[Mathf.Min(s, radii.Length) - 1];
                if (s > plain) Use(Wound, _kind == GuitarKind.Acoustic ? new Color(0.86f, 0.62f, 0.36f) : new Color(0.82f, 0.81f, 0.79f), 1f);
                else if (IsClassical) Use(Plain, new Color(0.88f, 0.87f, 0.82f), 1f);
                else Use(Metal, new Color(0.90f, 0.90f, 0.90f), 1f);

                Vector3 nut = new Vector3(StringX(s, 0f), StringAtNut, 0f), saddle = new Vector3(StringX(s, 1f), StringAtBridge, at);
                Vector3 end = _kind switch
                {
                    GuitarKind.DoubleCutElectric => new Vector3(saddle.x, _top + 0.007f, at + 0.013f),
                    GuitarKind.SingleCutElectric => new Vector3(saddle.x, _top + 0.012f, at + TailpieceBehindBridge * _size),
                    _ => new Vector3(saddle.x, _top + 0.0095f, at + 0.012f)
                };
                Rod(end, saddle, radius);
                Rod(saddle, nut, radius);
                Rod(nut, nut + Vector3.back * 0.005f, radius);

                Vector3 post = Post(s);
                Vector3 coil = IsClassical ? new Vector3(RollerAt(s).x, 0.0045f, RollerAt(s).z) : post + new Vector3(-Mathf.Sign(post.x) * 0.0033f, 0.0075f, 0f);
                if (_kind == GuitarKind.DoubleCutElectric) coil = post + new Vector3(0f, 0.0065f, 0.0033f);
                Rod(nut + Vector3.back * 0.005f, HeadFrame.position + HeadFrame.rotation * coil, radius);
                _frame = HeadFrame;
                if (IsClassical) Rod(new Vector3(coil.x - 0.0022f, 0f, coil.z), new Vector3(coil.x + 0.0022f, 0f, coil.z), 0.0052f);
                else Rod(post + Vector3.up * 0.0045f, post + Vector3.up * 0.0085f, 0.0036f);
                _frame = Pose.identity;
            }
        }

        // ---- Mesh pieces ----

        void Use(int surface, Color color, float gloss)
        {
            _surface = new Vector2(surface, gloss);
            _color = color.linear;
        }

        /// <summary>Mirrors half an outline of (along, half width) into a smooth closed loop of (across, along).</summary>
        static List<Vector2> Outline(Vector2[] half, int perPoint, float size)
        {
            var side = new List<Vector2>();
            for (int i = 0; i < half.Length - 1; i++)
            {
                // Beyond the centre line the outline carries on as its own mirror image.
                Vector2 a = i > 0 ? half[i - 1] : new Vector2(half[1].x, -half[1].y), b = half[i], c = half[i + 1];
                Vector2 d = i + 2 < half.Length ? half[i + 2] : new Vector2(half[i].x, -half[i].y);
                for (int j = 0; j < perPoint; j++)
                {
                    float t = j / (float)perPoint;
                    Vector2 p = 0.5f * (2f * b + (c - a) * t + (2f * a - 5f * b + 4f * c - d) * (t * t) + (3f * b - a - 3f * c + d) * (t * t * t));
                    side.Add(new Vector2(Mathf.Max(p.y, 0f), p.x) * size);
                }
            }
            side.Add(new Vector2(half[half.Length - 1].y, half[half.Length - 1].x) * size);
            var loop = new List<Vector2>(side);
            for (int i = side.Count - 1; i >= 0; i--)
                if (side[i].x > 1e-6f) loop.Add(new Vector2(-side[i].x, side[i].y));
            return loop;
        }

        static Vector2 Outward(List<Vector2> loop, int i)
        {
            Vector2 along = (loop[(i + 1) % loop.Count] - loop[(i + loop.Count - 1) % loop.Count]).normalized;
            var normal = new Vector2(along.y, -along.x);
            // Loops run either way round, so compare with the direction away from the middle of the whole outline.
            float area = 0f;
            for (int k = 0; k < loop.Count; k++)
            {
                Vector2 a = loop[k], b = loop[(k + 1) % loop.Count];
                area += a.x * b.y - b.x * a.y;
            }
            return area > 0f ? normal : -normal;
        }

        void Fill(List<Vector2> loop, Vector2 middle, float inset, float y, Vector3 normal)
        {
            for (int i = 0; i < loop.Count; i++)
            {
                int next = (i + 1) % loop.Count;
                Vector2 a = loop[i] - Outward(loop, i) * inset, b = loop[next] - Outward(loop, next) * inset;
                Triangle(new Vector3(middle.x, y, middle.y), new Vector3(a.x, y, a.y), new Vector3(b.x, y, b.y), normal, normal, normal);
            }
        }

        /// <summary>A band around an outline. The lean is 0 where the band faces sideways, 1 where it faces up and -1 down.</summary>
        void Edge(List<Vector2> loop, float inset0, float y0, float lean0, float inset1, float y1, float lean1)
        {
            Vector3 At(int i, float inset, float y)
            {
                Vector2 p = loop[i] - Outward(loop, i) * inset;
                return new Vector3(p.x, y, p.y);
            }
            Vector3 Facing(int i, float lean)
            {
                Vector2 n = Outward(loop, i) * (1f - Mathf.Abs(lean));
                return new Vector3(n.x, lean, n.y);
            }
            for (int i = 0; i < loop.Count; i++)
            {
                int next = (i + 1) % loop.Count;
                Quad(At(i, inset0, y0), At(next, inset0, y0), At(next, inset1, y1), At(i, inset1, y1),
                    Facing(i, lean0), Facing(next, lean0), Facing(next, lean1), Facing(i, lean1));
            }
        }

        /// <summary>A curved sheet. The hint only says which of its sides is the outside.</summary>
        void Smooth(Vector3[,] points, Vector3 hint)
        {
            int rows = points.GetLength(0), columns = points.GetLength(1);
            Vector3 middle = Vector3.zero;
            foreach (Vector3 p in points) middle += p / points.Length;
            Vector3 Facing(int i, int j)
            {
                Vector3 n = Vector3.Cross(points[Mathf.Min(i + 1, rows - 1), j] - points[Mathf.Max(i - 1, 0), j],
                    points[i, Mathf.Min(j + 1, columns - 1)] - points[i, Mathf.Max(j - 1, 0)]).normalized;
                Vector3 mid = Vector3.Cross(points[1, columns / 2] - points[0, columns / 2], points[0, columns / 2 + 1] - points[0, columns / 2 - 1]);
                return Vector3.Dot(mid, hint) < 0f ? -n : n;
            }
            for (int i = 0; i + 1 < rows; i++)
                for (int j = 0; j + 1 < columns; j++)
                    Quad(points[i, j], points[i + 1, j], points[i + 1, j + 1], points[i, j + 1],
                        Facing(i, j), Facing(i + 1, j), Facing(i + 1, j + 1), Facing(i, j + 1));
        }

        void Box(Vector3 middle, Vector3 half)
        {
            for (int axis = 0; axis < 3; axis++)
                foreach (int side in new[] { -1, 1 })
                {
                    Vector3 n = Vector3.zero, u = Vector3.zero, v = Vector3.zero;
                    n[axis] = side;
                    u[(axis + 1) % 3] = half[(axis + 1) % 3];
                    v[(axis + 2) % 3] = half[(axis + 2) % 3];
                    Vector3 face = middle + n * half[axis];
                    Quad(face - u - v, face + u - v, face + u + v, face - u + v, n);
                }
        }

        static void Sideways(Vector3 along, out Vector3 u, out Vector3 v)
        {
            u = Vector3.Cross(along, Mathf.Abs(along.x) < 0.9f ? Vector3.right : Vector3.up).normalized;
            v = Vector3.Cross(along, u).normalized;
        }

        void Rod(Vector3 from, Vector3 to, float radius)
        {
            int around = radius < 0.001f ? 8 : 20;
            Vector3 along = (to - from).normalized;
            Sideways(along, out Vector3 u, out Vector3 v);
            for (int i = 0; i < around; i++)
            {
                float a = 2f * Mathf.PI * i / around, b = 2f * Mathf.PI * (i + 1) / around;
                Vector3 na = u * Mathf.Cos(a) + v * Mathf.Sin(a), nb = u * Mathf.Cos(b) + v * Mathf.Sin(b);
                Quad(from + na * radius, to + na * radius, to + nb * radius, from + nb * radius, na, na, nb, nb);
            }
            if (radius < 0.001f) return;
            Disc(from, radius, -along);
            Disc(to, radius, along);
        }

        void Disc(Vector3 middle, float radius, Vector3 normal)
        {
            Sideways(normal, out Vector3 u, out Vector3 v);
            const int around = 20;
            for (int i = 0; i < around; i++)
            {
                float a = 2f * Mathf.PI * i / around, b = 2f * Mathf.PI * (i + 1) / around;
                Triangle(middle, middle + (u * Mathf.Cos(a) + v * Mathf.Sin(a)) * radius, middle + (u * Mathf.Cos(b) + v * Mathf.Sin(b)) * radius,
                    normal, normal, normal);
            }
        }

        void Ball(Vector3 middle, Vector3 radii)
        {
            const int rows = 10, columns = 20;
            Vector3 At(int i, int j)
            {
                float a = Mathf.PI * i / rows, b = 2f * Mathf.PI * j / columns;
                return new Vector3(Mathf.Sin(a) * Mathf.Cos(b), Mathf.Cos(a), Mathf.Sin(a) * Mathf.Sin(b));
            }
            Vector3 Facing(Vector3 p) => new Vector3(p.x / radii.x, p.y / radii.y, p.z / radii.z).normalized;
            for (int i = 0; i < rows; i++)
                for (int j = 0; j < columns; j++)
                {
                    Vector3 a = At(i, j), b = At(i + 1, j), c = At(i + 1, j + 1), d = At(i, j + 1);
                    Quad(middle + Vector3.Scale(a, radii), middle + Vector3.Scale(b, radii), middle + Vector3.Scale(c, radii), middle + Vector3.Scale(d, radii),
                        Facing(a), Facing(b), Facing(c), Facing(d));
                }
        }

        void Quad(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector3 normal) => Quad(a, b, c, d, normal, normal, normal, normal);

        void Quad(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector3 na, Vector3 nb, Vector3 nc, Vector3 nd)
        {
            Triangle(a, b, c, na, nb, nc);
            Triangle(a, c, d, na, nc, nd);
        }

        /// <summary>Winds itself so that the visible side is the one the normals point out of.</summary>
        void Triangle(Vector3 a, Vector3 b, Vector3 c, Vector3 na, Vector3 nb, Vector3 nc)
        {
            Vector3 face = Vector3.Cross(b - a, c - a);
            if (face.sqrMagnitude < 1e-20f) return;
            if (Vector3.Dot(face, na + nb + nc) < 0f != _mirror)
            {
                (b, c) = (c, b);
                (nb, nc) = (nc, nb);
            }
            Vertex(a, na);
            Vertex(b, nb);
            Vertex(c, nc);
        }

        void Vertex(Vector3 position, Vector3 normal)
        {
            _triangles.Add(_positions.Count);
            position = _frame.position + _frame.rotation * position;
            normal = (_frame.rotation * normal).normalized;
            _positions.Add(_mirror ? new Vector3(-position.x, position.y, position.z) : position);
            _normals.Add(_mirror ? new Vector3(-normal.x, normal.y, normal.z) : normal);
            _colors.Add(_color);
            _surfaces.Add(_surface);
        }
    }
}
#endif
