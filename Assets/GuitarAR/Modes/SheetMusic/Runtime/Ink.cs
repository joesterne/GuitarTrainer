using System;
using System.Collections.Generic;
using GuitarAR.Songs;
using UnityEngine;

namespace GuitarAR.Modes.SheetMusic
{
    enum Tone : byte { Ink, Paper, Faint, Accent }

    struct InkText
    {
        public string Text;
        /// <summary>On the baseline.</summary>
        public Vector2 At;
        public float Size;
        /// <summary>0 starts at the point, 0.5 is centred on it, 1 ends there.</summary>
        public float Align;
        public bool Bold;
        public Tone Tone;
    }

    /// <summary>
    /// Shapes and words of a drawing, not yet tied to Unity objects, so pages can be made on another thread.
    /// The unit is a staff space, the distance between two staff lines. Y points up.
    /// </summary>
    sealed class Ink
    {
        public readonly List<Vector2> Points = new List<Vector2>();
        /// <summary>For thin lines, how far each corner is from the line's middle. The shader keeps them visible from afar.</summary>
        public readonly List<Vector2> Edges = new List<Vector2>();
        public readonly List<Tone> Tones = new List<Tone>();
        public readonly List<int> Triangles = new List<int>();
        public readonly List<InkText> Texts = new List<InkText>();
        public float Top = float.MinValue, Bottom = float.MaxValue, Left = float.MaxValue, Right = float.MinValue;

        public bool IsEmpty => Points.Count == 0 && Texts.Count == 0;

        int Corner(Vector2 p, Tone tone, Vector2 edge = default)
        {
            Points.Add(p);
            Edges.Add(edge);
            Tones.Add(tone);
            Cover(p);
            return Points.Count - 1;
        }

        void Cover(Vector2 p)
        {
            Top = Mathf.Max(Top, p.y);
            Bottom = Mathf.Min(Bottom, p.y);
            Left = Mathf.Min(Left, p.x);
            Right = Mathf.Max(Right, p.x);
        }

        void Triangle(int a, int b, int c)
        {
            Triangles.Add(a);
            Triangles.Add(b);
            Triangles.Add(c);
        }

        public void Quad(Vector2 a, Vector2 b, Vector2 c, Vector2 d, Tone tone = Tone.Ink)
        {
            int first = Corner(a, tone);
            Corner(b, tone);
            Corner(c, tone);
            Corner(d, tone);
            Triangle(first, first + 1, first + 2);
            Triangle(first, first + 2, first + 3);
        }

        public void Box(float x0, float y0, float x1, float y1, Tone tone = Tone.Ink) =>
            Quad(new Vector2(x0, y0), new Vector2(x0, y1), new Vector2(x1, y1), new Vector2(x1, y0), tone);

        /// <summary>A thin straight line with square ends.</summary>
        public void Line(float x0, float y0, float x1, float y1, float width, Tone tone = Tone.Ink)
        {
            Vector2 a = new Vector2(x0, y0), b = new Vector2(x1, y1), along = (b - a).normalized;
            Vector2 side = new Vector2(-along.y, along.x) * (width / 2);
            int first = Corner(a + side, tone, side);
            Corner(b + side, tone, side);
            Corner(b - side, tone, -side);
            Corner(a - side, tone, -side);
            Triangle(first, first + 1, first + 2);
            Triangle(first, first + 2, first + 3);
        }

        public void Ellipse(Vector2 centre, float rx, float ry, float degrees = 0, Tone tone = Tone.Ink)
        {
            const int corners = 20;
            int middle = Corner(centre, tone);
            for (int i = 0; i < corners; i++) Corner(OnEllipse(centre, rx, ry, degrees, i / (float)corners), tone);
            for (int i = 0; i < corners; i++) Triangle(middle, middle + 1 + i, middle + 1 + (i + 1) % corners);
        }

        /// <summary>An oval with an oval hole, each with its own tilt.</summary>
        public void Ring(Vector2 centre, float rx, float ry, float degrees, float holeX, float holeY, float holeDegrees, Tone tone = Tone.Ink)
        {
            const int corners = 24;
            int first = Points.Count;
            for (int i = 0; i < corners; i++)
            {
                float t = i / (float)corners;
                Corner(OnEllipse(centre, rx, ry, degrees, t), tone);
                Corner(OnEllipse(centre, holeX, holeY, holeDegrees, t - (holeDegrees - degrees) / 360f), tone);
            }
            for (int i = 0; i < corners; i++)
            {
                int a = first + i * 2, b = first + (i + 1) % corners * 2;
                Triangle(a, b, b + 1);
                Triangle(a, b + 1, a + 1);
            }
        }

        static Vector2 OnEllipse(Vector2 centre, float rx, float ry, float degrees, float turn)
        {
            float a = turn * Mathf.PI * 2, tilt = degrees * Mathf.Deg2Rad;
            float x = Mathf.Cos(a) * rx, y = Mathf.Sin(a) * ry;
            return centre + new Vector2(x * Mathf.Cos(tilt) - y * Mathf.Sin(tilt), x * Mathf.Sin(tilt) + y * Mathf.Cos(tilt));
        }

        /// <summary>
        /// A pen stroke through the points, given as x, y, width, x, y, width and so on. It is rounded
        /// between them, and drawn at an offset and scale. A negative scale in y turns it upside down.
        /// </summary>
        public void Stroke(Vector2 at, Vector2 scale, float[] path, int steps = 6, Tone tone = Tone.Ink)
        {
            int count = path.Length / 3;
            Vector3 P(int i)
            {
                i = Mathf.Clamp(i, 0, count - 1) * 3;
                return new Vector3(path[i] * scale.x, path[i + 1] * scale.y, path[i + 2] * Mathf.Abs(scale.y));
            }

            var line = new List<Vector3>();
            for (int i = 0; i < count - 1; i++)
                for (int s = 0; s < steps; s++) line.Add(Smooth(P(i - 1), P(i), P(i + 1), P(i + 2), s / (float)steps));
            line.Add(P(count - 1));

            int first = Points.Count;
            for (int i = 0; i < line.Count; i++)
            {
                Vector2 along = ((Vector2)(line[Mathf.Min(i + 1, line.Count - 1)] - line[Mathf.Max(i - 1, 0)])).normalized;
                Vector2 side = new Vector2(-along.y, along.x) * (Mathf.Max(0.02f, line[i].z) / 2);
                Corner(at + (Vector2)line[i] + side, tone);
                Corner(at + (Vector2)line[i] - side, tone);
                if (i == 0) continue;
                int a = first + (i - 1) * 2;
                Triangle(a, a + 2, a + 3);
                Triangle(a, a + 3, a + 1);
            }
        }

        static Vector3 Smooth(Vector3 a, Vector3 b, Vector3 c, Vector3 d, float t) =>
            0.5f * (2f * b + (c - a) * t + (2f * a - 5f * b + 4f * c - d) * (t * t) + (3f * b - a - 3f * c + d) * (t * t * t));

        /// <summary>A tie or slur. A positive height bends up.</summary>
        public void Arc(float x0, float y0, float x1, float y1, float height)
        {
            Vector2 at = new Vector2(x0, y0);
            float w = x1 - x0, rise = y1 - y0;
            Stroke(at, Vector2.one, new[]
            {
                0, 0, 0.06f, w * 0.25f, rise * 0.25f + height * 0.8f, 0.17f, w * 0.5f, rise * 0.5f + height, 0.22f,
                w * 0.75f, rise * 0.75f + height * 0.8f, 0.17f, w, rise, 0.06f
            });
        }

        public void Write(string text, float x, float y, float size, float align = 0, bool bold = false, Tone tone = Tone.Ink)
        {
            if (string.IsNullOrEmpty(text)) return;
            Texts.Add(new InkText { Text = text, At = new Vector2(x, y), Size = size, Align = align, Bold = bold, Tone = tone });
            Cover(new Vector2(x, y + size * 0.75f));
            Cover(new Vector2(x, y - size * 0.2f));
        }

        public void Add(Ink other, Vector2 offset)
        {
            int first = Points.Count;
            foreach (Vector2 p in other.Points) Points.Add(p + offset);
            Edges.AddRange(other.Edges);
            Tones.AddRange(other.Tones);
            foreach (int i in other.Triangles) Triangles.Add(first + i);
            foreach (InkText text in other.Texts)
            {
                InkText moved = text;
                moved.At += offset;
                Texts.Add(moved);
            }
            if (other.IsEmpty) return;
            Cover(new Vector2(other.Left, other.Top) + offset);
            Cover(new Vector2(other.Right, other.Bottom) + offset);
        }
    }

    /// <summary>
    /// The music signs, drawn for this app with simple shapes, so that no music font has to be bundled.
    /// </summary>
    static class Signs
    {
        public const float HeadHalf = 0.62f, StemWidth = 0.13f, LineWidth = 0.12f;

        static readonly float[] Treble =
        {
            1.62f, -0.42f, 0.10f, 1.05f, -0.28f, 0.16f, 0.92f, 0.28f, 0.24f, 1.38f, 0.82f, 0.32f, 2.02f, 0.62f, 0.34f, 2.30f, -0.08f, 0.32f,
            1.98f, -0.78f, 0.24f, 1.30f, -1.00f, 0.18f, 0.55f, -0.72f, 0.28f, 0.14f, 0.05f, 0.36f, 0.32f, 1.00f, 0.38f, 0.95f, 1.85f, 0.36f,
            1.60f, 2.62f, 0.32f, 1.92f, 3.45f, 0.24f, 1.80f, 4.12f, 0.14f, 1.52f, 4.32f, 0.10f, 1.18f, 3.90f, 0.16f, 1.02f, 3.10f, 0.20f,
            1.16f, 1.80f, 0.17f, 1.48f, 0.00f, 0.15f, 1.78f, -1.70f, 0.15f, 1.55f, -2.42f, 0.15f, 1.05f, -2.62f, 0.12f, 0.66f, -2.35f, 0.10f
        };

        static readonly float[] Bass =
        {
            0.12f, 0.05f, 0.10f, 0.22f, 0.62f, 0.14f, 0.80f, 1.00f, 0.20f, 1.48f, 0.78f, 0.36f, 1.72f, 0.08f, 0.44f, 1.50f, -0.85f, 0.36f,
            0.95f, -1.65f, 0.20f, 0.05f, -2.35f, 0.07f
        };

        static readonly float[] Flag =
        {
            0f, -0.10f, 0.40f, 0.14f, -0.75f, 0.42f, 0.66f, -1.35f, 0.28f, 0.98f, -2.05f, 0.18f, 0.74f, -3.00f, 0.05f
        };

        static readonly float[] FlatBowl =
        {
            -0.34f, 0.28f, 0.10f, -0.02f, 0.52f, 0.20f, 0.30f, 0.30f, 0.32f, 0.12f, -0.22f, 0.24f, -0.34f, -0.72f, 0.08f
        };

        /// <summary>At the left edge, on the line that the clef names.</summary>
        public static void Clef(Ink ink, char sign, float x, float y)
        {
            var at = new Vector2(x, y);
            switch (sign)
            {
                case 'F':
                    ink.Stroke(at, Vector2.one, Bass);
                    ink.Ellipse(at + new Vector2(0.44f, 0.02f), 0.36f, 0.36f);
                    ink.Ellipse(at + new Vector2(2.35f, 0.5f), 0.2f, 0.2f);
                    ink.Ellipse(at + new Vector2(2.35f, -0.5f), 0.2f, 0.2f);
                    break;
                case 'C':
                    ink.Box(x, y - 2, x + 0.45f, y + 2);
                    ink.Box(x + 0.65f, y - 2, x + 0.80f, y + 2);
                    foreach (int up in new[] { 1, -1 })
                        ink.Stroke(at, new Vector2(1, up), new[]
                        {
                            0.80f, 0.02f, 0.1f, 1.12f, 0.45f, 0.16f, 1.62f, 0.42f, 0.24f, 2.02f, 1.05f, 0.38f, 1.62f, 1.82f, 0.2f, 1.15f, 1.55f, 0.3f
                        });
                    break;
                case 'P':
                    ink.Box(x + 0.5f, y - 1, x + 0.95f, y + 1);
                    ink.Box(x + 1.35f, y - 1, x + 1.80f, y + 1);
                    break;
                default:
                    ink.Stroke(at, Vector2.one, Treble, 8);
                    ink.Ellipse(at + new Vector2(0.94f, -2.18f), 0.36f, 0.36f);
                    break;
            }
        }

        /// <summary>Centred on the note.</summary>
        public static void Accidental(Ink ink, int alter, float x, float y, float scale = 1)
        {
            switch (alter)
            {
                case 1:
                    ink.Line(x - 0.2f * scale, y - 1.42f * scale, x - 0.2f * scale, y + 1.28f * scale, 0.12f);
                    ink.Line(x + 0.2f * scale, y - 1.28f * scale, x + 0.2f * scale, y + 1.42f * scale, 0.12f);
                    foreach (int side in new[] { -1, 1 }) Slant(ink, x, y + side * 0.5f * scale, 0.5f * scale, 0.32f * scale);
                    break;
                case 0:
                    ink.Line(x - 0.3f * scale, y - 0.72f * scale, x - 0.3f * scale, y + 1.42f * scale, 0.12f);
                    ink.Line(x + 0.3f * scale, y - 1.42f * scale, x + 0.3f * scale, y + 0.72f * scale, 0.12f);
                    foreach (int side in new[] { -1, 1 }) Slant(ink, x, y + side * 0.48f * scale, 0.3f * scale, 0.32f * scale);
                    break;
                case -1:
                case -2:
                    for (int i = 0; i < -alter; i++)
                    {
                        float left = x + (i - (-alter - 1) * 0.5f) * 0.75f * scale;
                        ink.Line(left - 0.34f * scale, y - 0.72f * scale, left - 0.34f * scale, y + 1.85f * scale, 0.12f);
                        ink.Stroke(new Vector2(left, y), Vector2.one * scale, FlatBowl);
                    }
                    break;
                case 2:
                    Cross(ink, x, y, 0.42f * scale, 0.2f * scale);
                    foreach (int sx in new[] { -1, 1 })
                        foreach (int sy in new[] { -1, 1 })
                            ink.Ellipse(new Vector2(x + sx * 0.38f * scale, y + sy * 0.38f * scale), 0.17f * scale, 0.17f * scale);
                    break;
            }
        }

        static void Slant(Ink ink, float x, float y, float half, float thick)
        {
            float rise = half * 0.28f;
            ink.Quad(new Vector2(x - half, y - rise - thick / 2), new Vector2(x - half, y - rise + thick / 2),
                new Vector2(x + half, y + rise + thick / 2), new Vector2(x + half, y + rise - thick / 2));
        }

        public static void Cross(Ink ink, float x, float y, float half, float width)
        {
            ink.Line(x - half, y - half, x + half, y + half, width);
            ink.Line(x - half, y + half, x + half, y - half, width);
        }

        public static void Head(Ink ink, NoteValue value, bool cross, float x, float y, float scale = 1)
        {
            var at = new Vector2(x, y);
            if (cross && value.Denominator >= 4) Cross(ink, x, y, 0.45f * scale, 0.17f * scale);
            else if (cross) ink.Ring(at, 0.6f, 0.6f, 45, 0.42f, 0.42f, 45);
            else if (value.Denominator >= 4) ink.Ellipse(at, 0.66f * scale, 0.45f * scale, 24);
            else if (value.Denominator == 2) ink.Ring(at, 0.67f * scale, 0.46f * scale, 24, 0.55f * scale, 0.22f * scale, 34);
            else
            {
                ink.Ring(at, 0.86f, 0.52f, 0, 0.42f, 0.34f, 60);
                if (value.Denominator != 0) return;
                ink.Line(x - 1.05f, y - 0.55f, x - 1.05f, y + 0.55f, 0.13f);
                ink.Line(x + 1.05f, y - 0.55f, x + 1.05f, y + 0.55f, 0.13f);
            }
        }

        public static void Flags(Ink ink, int count, bool up, float x, float stemEnd, float scale = 1)
        {
            for (int i = 0; i < count; i++)
                ink.Stroke(new Vector2(x, stemEnd + (up ? -i : i) * 0.8f * scale), new Vector2(scale, (up ? 1 : -1) * (count > 1 ? 0.8f : 1f) * scale), Flag);
        }

        /// <summary>Centred on the point. Whole and half rests lie against a line half a space above or below it.</summary>
        public static void Rest(Ink ink, int denominator, float x, float y)
        {
            var at = new Vector2(x, y);
            switch (denominator)
            {
                case 0: ink.Box(x - 0.3f, y, x + 0.3f, y + 1); break;
                case 1: ink.Box(x - 0.65f, y + 0.5f, x + 0.65f, y + 1); break;
                case 2: ink.Box(x - 0.65f, y, x + 0.65f, y + 0.5f); break;
                case 4:
                    ink.Stroke(at, Vector2.one, new[] { -0.30f, 1.50f, 0.10f, 0.05f, 1.02f, 0.26f, 0.34f, 0.62f, 0.34f }, 4);
                    ink.Stroke(at, Vector2.one, new[] { 0.36f, 0.70f, 0.12f, 0.02f, 0.30f, 0.50f, -0.18f, 0.02f, 0.40f }, 4);
                    ink.Stroke(at, Vector2.one, new[] { -0.26f, 0.12f, 0.14f, 0.12f, -0.30f, 0.30f, 0.46f, -0.78f, 0.10f }, 4);
                    ink.Stroke(at, Vector2.one, new[] { 0.44f, -0.74f, 0.08f, -0.02f, -0.58f, 0.26f, -0.32f, -0.80f, 0.30f, -0.16f, -1.18f, 0.20f, 0.16f, -1.50f, 0.05f });
                    break;
                default:
                    int hooks = Mathf.Max(1, Mathf.RoundToInt(Mathf.Log(denominator, 2)) - 2);
                    float top = 0.75f + (hooks - 1) / 2, bottom = -1f - (hooks - 1) * 0.5f, lean = 0.32f;
                    float X(float h) => 0.45f + (h - top) * lean;
                    ink.Line(x + X(top), y + top, x + X(bottom), y + bottom, 0.15f);
                    for (int i = 0; i < hooks; i++)
                    {
                        float h = top - i;
                        ink.Ellipse(at + new Vector2(X(h) - 0.72f, h - 0.14f), 0.25f, 0.25f);
                        ink.Stroke(at + new Vector2(X(h), h), Vector2.one, new[] { -0.75f, -0.32f, 0.10f, -0.36f, -0.42f, 0.16f, 0f, 0f, 0.08f });
                    }
                    break;
            }
        }

        public static void Segno(Ink ink, float x, float y)
        {
            var at = new Vector2(x, y);
            ink.Stroke(at, Vector2.one, new[] { 0.45f, 0.55f, 0.2f, 0.1f, 0.95f, 0.12f, -0.42f, 0.62f, 0.26f, 0f, 0f, 0.4f, 0.42f, -0.62f, 0.26f, -0.1f, -0.95f, 0.12f, -0.45f, -0.55f, 0.2f });
            ink.Line(x - 0.65f, y - 0.95f, x + 0.65f, y + 0.95f, 0.13f);
            ink.Ellipse(at + new Vector2(-0.68f, 0.05f), 0.15f, 0.15f);
            ink.Ellipse(at + new Vector2(0.68f, -0.05f), 0.15f, 0.15f);
        }

        public static void Coda(Ink ink, float x, float y)
        {
            ink.Ring(new Vector2(x, y), 0.62f, 0.8f, 0, 0.4f, 0.68f, 0);
            ink.Line(x - 1f, y, x + 1f, y, 0.13f);
            ink.Line(x, y - 1.15f, x, y + 1.15f, 0.13f);
        }
    }
}
