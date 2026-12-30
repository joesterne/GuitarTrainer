using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace GuitarAR.Modes.Chords
{
    /// <summary>
    /// Builds a piece of guitar neck with the chord's notes on it, in neck space and for a right-handed guitar.
    /// Rings and crosses beside the first fret mark open strings and strings that aren't played.
    /// </summary>
    internal sealed class NeckMesh
    {
        /// <summary>How many frets are drawn. The same for every chord, so that the size never jumps.</summary>
        public const int FretsShown = 5;

        static readonly Color Board = new Color(0.20f, 0.13f, 0.10f), Back = new Color(0.45f, 0.28f, 0.16f), Wire = new Color(0.80f, 0.80f, 0.78f),
            Nut = new Color(0.95f, 0.92f, 0.82f), Dot = new Color(0.62f, 0.58f, 0.50f), Ringing = new Color(0.98f, 0.90f, 0.66f),
            Silent = new Color(0.42f, 0.40f, 0.38f), Sign = new Color(0.95f, 0.95f, 0.98f), Cross = new Color(1f, 0.42f, 0.38f);

        readonly List<Vector3> _vertices = new List<Vector3>();
        readonly List<Vector3> _normals = new List<Vector3>();
        readonly List<Color> _colors = new List<Color>();
        readonly List<int> _triangles = new List<int>();
        readonly GuitarNeckShape _shape;

        NeckMesh(GuitarNeckShape shape) { _shape = shape; }

        /// <summary>The fret just before the part that is drawn. 0 means that the nut is in view.</summary>
        public static int FirstFret(ChordVoicing voicing) => voicing.HighestFret <= FretsShown - 1 ? 0 : voicing.LowestFret - 1;

        public static float HalfWidth(GuitarNeckShape shape, float z) => HalfSpread(shape, z) + 0.004f;
        static float HalfSpread(GuitarNeckShape shape, float z) => Mathf.Lerp(shape.StringSpreadAtNut, shape.StringSpreadAtBridge, z / shape.ScaleLength) * 0.5f;

        /// <param name="fingerColors">Indexed by <see cref="Finger"/>.</param>
        public static void Fill(Mesh mesh, GuitarNeckShape shape, ChordVoicing voicing, Color[] fingerColors)
        {
            shape.LeftHanded = false;
            var b = new NeckMesh(shape);
            b.Build(voicing, fingerColors);
            mesh.Clear();
            mesh.SetVertices(b._vertices);
            mesh.SetNormals(b._normals);
            mesh.SetColors(b._colors);
            mesh.SetTriangles(b._triangles, 0);
            mesh.RecalculateBounds();
        }

        void Build(ChordVoicing voicing, Color[] fingerColors)
        {
            int first = FirstFret(voicing);
            float from = _shape.FretDistance(first) - (first == 0 ? 0.004f : 0.006f), to = _shape.FretDistance(first + FretsShown) + 0.006f;
            Wood(from, to);

            for (int fret = first; fret <= first + FretsShown; fret++)
            {
                float z = _shape.FretDistance(fret), half = HalfWidth(_shape, z);
                if (fret == 0) Box(new Vector3(-half, 0f, z - 0.004f), new Vector3(half, 0.0022f, z), Nut);
                else Box(new Vector3(-half, 0f, z - 0.0009f), new Vector3(half, 0.0011f, z + 0.0009f), Wire);
                if (fret > first) Inlay(fret);
            }

            foreach (FretNote note in voicing.Notes)
            {
                float thick = Mathf.Lerp(0.0005f, 0.0011f, (note.String - 1) / 5f);
                Vector3 a = StringAt(note.String, from), c = StringAt(note.String, to);
                Bar(a, c, thick, note.Muted ? Silent : Ringing);

                Vector3 beside = StringAt(note.String, from - 0.0075f);
                if (note.Muted) CrossSign(beside);
                else if (note.Fret == 0) Disc(beside, 0.0028f, 0.0017f, Sign);
            }

            for (var f = Finger.Index; f <= Finger.Little; f++)
            {
                FretNote[] pressed = voicing.PressedBy(f).OrderBy(n => n.String).ToArray();
                if (pressed.Length == 0) continue;
                Vector3 at = ChordHandSolver.PressPoint(_shape, voicing, f);
                at.y = 0.0034f;
                Color color = fingerColors[(int)f];
                float half = HalfSpread(_shape, at.z);
                Vector3 end = at;
                end.x = ((pressed[0].String - 1) / 5f - 0.5f) * 2f * half;
                Disc(at, 0.0056f, 0f, color);
                if (pressed.Length == 1) continue;
                Disc(end, 0.0056f, 0f, color);
                Quad(new Vector3(end.x, at.y, at.z - 0.0056f), new Vector3(end.x, at.y, at.z + 0.0056f),
                    new Vector3(at.x, at.y, at.z + 0.0056f), new Vector3(at.x, at.y, at.z - 0.0056f), Vector3.up, color, 0f);
            }
        }

        Vector3 StringAt(int stringNumber, float z) =>
            new Vector3(((stringNumber - 1) / 5f - 0.5f) * 2f * HalfSpread(_shape, z), 0.0022f, z);

        void Inlay(int fret)
        {
            int inOctave = fret % 12;
            float z = (_shape.FretDistance(fret - 1) + _shape.FretDistance(fret)) * 0.5f;
            if (inOctave == 0)
            {
                Disc(new Vector3(-0.0105f, 0.0003f, z), 0.0028f, 0f, Dot, 1f);
                Disc(new Vector3(0.0105f, 0.0003f, z), 0.0028f, 0f, Dot, 1f);
            }
            else if (inOctave is 3 or 5 or 7 or 9) Disc(new Vector3(0f, 0.0003f, z), 0.0028f, 0f, Dot, 1f);
        }

        /// <summary>A flat fretboard on a rounded back.</summary>
        void Wood(float from, float to)
        {
            const int steps = 14;
            const float board = 0.006f, depth = 0.016f;
            float a = HalfWidth(_shape, from), c = HalfWidth(_shape, to);
            Quad(new Vector3(-a, 0f, from), new Vector3(-c, 0f, to), new Vector3(c, 0f, to), new Vector3(a, 0f, from), Vector3.up, Board, 1f);
            Quad(new Vector3(-a, -board, from), new Vector3(-c, -board, to), new Vector3(-c, 0f, to), new Vector3(-a, 0f, from), Vector3.left, Board, 1f);
            Quad(new Vector3(a, 0f, from), new Vector3(c, 0f, to), new Vector3(c, -board, to), new Vector3(a, -board, from), Vector3.right, Board, 1f);

            for (int end = 0; end < 2; end++)
            {
                float z = end == 0 ? from : to, h = end == 0 ? a : c;
                Vector3 normal = end == 0 ? Vector3.back : Vector3.forward;
                Quad(new Vector3(-h, 0f, z), new Vector3(h, 0f, z), new Vector3(h, -board, z), new Vector3(-h, -board, z), normal, Board, 1f);
                for (int i = 0; i < steps; i++)
                {
                    Vector3 p = Rim(i, h, z), q = Rim(i + 1, h, z), m = new Vector3(0f, -board, z);
                    Quad(m, p, q, m, normal, Back, 1f);
                }
            }
            for (int i = 0; i < steps; i++)
            {
                float middle = (i + 0.5f) * Mathf.PI / steps;
                Quad(Rim(i, a, from), Rim(i + 1, a, from), Rim(i + 1, c, to), Rim(i, c, to), new Vector3(Mathf.Cos(middle), -Mathf.Sin(middle), 0f), Back, 1f);
            }

            static Vector3 Rim(int i, float half, float z)
            {
                float angle = i * Mathf.PI / steps;
                return new Vector3(Mathf.Cos(angle) * half, -board - Mathf.Sin(angle) * depth, z);
            }
        }

        void Box(Vector3 min, Vector3 max, Color color)
        {
            Quad(new Vector3(min.x, max.y, min.z), new Vector3(min.x, max.y, max.z), max, new Vector3(max.x, max.y, min.z), Vector3.up, color, 1f);
            Quad(min, new Vector3(min.x, max.y, min.z), new Vector3(max.x, max.y, min.z), new Vector3(max.x, min.y, min.z), Vector3.back, color, 1f);
            Quad(new Vector3(min.x, min.y, max.z), new Vector3(min.x, max.y, max.z), max, new Vector3(max.x, min.y, max.z), Vector3.forward, color, 1f);
            Quad(min, new Vector3(min.x, max.y, min.z), new Vector3(min.x, max.y, max.z), new Vector3(min.x, min.y, max.z), Vector3.left, color, 1f);
            Quad(new Vector3(max.x, min.y, min.z), new Vector3(max.x, max.y, min.z), max, new Vector3(max.x, min.y, max.z), Vector3.right, color, 1f);
        }

        /// <summary>A string: a strip with a ridge, which is round enough at this size.</summary>
        void Bar(Vector3 a, Vector3 b, float radius, Color color)
        {
            Vector3 side = Vector3.right * radius, up = Vector3.up * radius, down = Vector3.down * a.y;
            Quad(a - side, b - side, b + up, a + up, (Vector3.left + Vector3.up).normalized, color, 0.7f);
            Quad(a + up, b + up, b + side, a + side, (Vector3.right + Vector3.up).normalized, color, 0.7f);
            Quad(a - side + down * 0.5f, b - side + down * 0.5f, b - side, a - side, Vector3.left, color, 0.7f);
            Quad(a + side, b + side, b + side + down * 0.5f, a + side + down * 0.5f, Vector3.right, color, 0.7f);
        }

        void Disc(Vector3 centre, float radius, float hole, Color color, float shading = 0f)
        {
            const int sides = 28;
            for (int i = 0; i < sides; i++)
            {
                Vector3 p = Around(i), q = Around(i + 1);
                Quad(centre + p * hole, centre + p * radius, centre + q * radius, centre + q * hole, Vector3.up, color, shading);
            }

            static Vector3 Around(int i)
            {
                float angle = i * 2f * Mathf.PI / sides;
                return new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle));
            }
        }

        void CrossSign(Vector3 centre)
        {
            for (int i = -1; i <= 1; i += 2)
            {
                Vector3 along = new Vector3(i, 0f, 1f).normalized * 0.0033f, aside = new Vector3(1f, 0f, -i).normalized * 0.0006f;
                Quad(centre - along - aside, centre + along - aside, centre + along + aside, centre - along + aside, Vector3.up, Cross, 0f);
            }
        }

        void Quad(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector3 normal, Color color, float shading)
        {
            Vector3 facing = Vector3.Cross(b - a, c - a) + Vector3.Cross(c - a, d - a);
            if (Vector3.Dot(facing, normal) < 0f) (b, d) = (d, b);
            int first = _vertices.Count;
            _vertices.Add(a); _vertices.Add(b); _vertices.Add(c); _vertices.Add(d);
            Color linear = color.linear;
            linear.a = shading;
            for (int i = 0; i < 4; i++)
            {
                _normals.Add(normal);
                _colors.Add(linear);
            }
            _triangles.Add(first); _triangles.Add(first + 1); _triangles.Add(first + 2);
            _triangles.Add(first); _triangles.Add(first + 2); _triangles.Add(first + 3);
        }
    }
}
