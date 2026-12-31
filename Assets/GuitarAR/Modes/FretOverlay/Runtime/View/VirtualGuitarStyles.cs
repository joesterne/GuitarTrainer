#if UNITY_EDITOR
using System.Collections.Generic;
using UnityEngine;

namespace GuitarAR.Modes.FretOverlay
{
    // The parts that differ between styles. Outlines are (across, along) in metres from the nut, with the thick strings at +X.
    public sealed partial class VirtualGuitar
    {
        const float TailpieceBehindBridge = 0.042f;

        static readonly Color Chrome = new Color(0.90f, 0.89f, 0.87f), Black = new Color(0.04f, 0.04f, 0.045f), White = new Color(0.94f, 0.93f, 0.89f);
        static readonly Pose FlatHeadstockFrame = new Pose(new Vector3(0f, -0.0070f, -0.004f), Quaternion.Euler(-2f, 0f, 0f));

        static readonly Vector2[] HalfClassicalBody =
        {
            new Vector2(0f, 0f), new Vector2(0.001f, 0.042f), new Vector2(0.013f, 0.090f), new Vector2(0.045f, 0.128f), new Vector2(0.090f, 0.141f),
            new Vector2(0.140f, 0.133f), new Vector2(0.182f, 0.120f), new Vector2(0.215f, 0.117f), new Vector2(0.255f, 0.128f),
            new Vector2(0.305f, 0.158f), new Vector2(0.355f, 0.180f), new Vector2(0.400f, 0.184f), new Vector2(0.440f, 0.164f),
            new Vector2(0.470f, 0.118f), new Vector2(0.484f, 0.060f), new Vector2(0.487f, 0f)
        };

        static readonly Vector2[] HalfClassicalHeadstock =
        {
            new Vector2(0f, 0.0255f), new Vector2(0.012f, 0.0265f), new Vector2(0.026f, 0.0340f), new Vector2(0.040f, 0.0365f), new Vector2(0.090f, 0.0365f),
            new Vector2(0.160f, 0.0370f), new Vector2(0.172f, 0.0360f), new Vector2(0.178f, 0.026f), new Vector2(0.184f, 0.012f), new Vector2(0.187f, 0f)
        };

        static readonly Vector2[] DoubleCutBody =
        {
            new Vector2(0.030f, 0.430f), new Vector2(0.052f, 0.424f), new Vector2(0.074f, 0.400f), new Vector2(0.092f, 0.364f), new Vector2(0.112f, 0.343f),
            new Vector2(0.136f, 0.350f), new Vector2(0.153f, 0.385f), new Vector2(0.157f, 0.430f), new Vector2(0.149f, 0.480f), new Vector2(0.133f, 0.530f),
            new Vector2(0.124f, 0.572f), new Vector2(0.129f, 0.617f), new Vector2(0.146f, 0.665f), new Vector2(0.160f, 0.710f), new Vector2(0.157f, 0.752f),
            new Vector2(0.133f, 0.785f), new Vector2(0.090f, 0.800f), new Vector2(0.030f, 0.804f), new Vector2(-0.030f, 0.802f), new Vector2(-0.090f, 0.793f),
            new Vector2(-0.136f, 0.768f), new Vector2(-0.161f, 0.727f), new Vector2(-0.166f, 0.680f), new Vector2(-0.155f, 0.630f), new Vector2(-0.138f, 0.585f),
            new Vector2(-0.129f, 0.545f), new Vector2(-0.134f, 0.500f), new Vector2(-0.146f, 0.460f), new Vector2(-0.151f, 0.423f), new Vector2(-0.141f, 0.396f),
            new Vector2(-0.119f, 0.390f), new Vector2(-0.096f, 0.405f), new Vector2(-0.077f, 0.433f), new Vector2(-0.055f, 0.451f), new Vector2(-0.030f, 0.455f)
        };

        static readonly Vector2[] DoubleCutGuard =
        {
            new Vector2(0.033f, 0.450f), new Vector2(0.066f, 0.440f), new Vector2(0.091f, 0.412f), new Vector2(0.111f, 0.392f), new Vector2(0.121f, 0.412f),
            new Vector2(0.104f, 0.468f), new Vector2(0.076f, 0.520f), new Vector2(0.056f, 0.578f), new Vector2(0.047f, 0.622f), new Vector2(0f, 0.627f),
            new Vector2(-0.047f, 0.627f), new Vector2(-0.063f, 0.655f), new Vector2(-0.092f, 0.698f), new Vector2(-0.126f, 0.700f), new Vector2(-0.141f, 0.662f),
            new Vector2(-0.129f, 0.605f), new Vector2(-0.112f, 0.550f), new Vector2(-0.115f, 0.500f), new Vector2(-0.129f, 0.450f), new Vector2(-0.127f, 0.416f),
            new Vector2(-0.108f, 0.416f), new Vector2(-0.086f, 0.446f), new Vector2(-0.060f, 0.466f), new Vector2(-0.033f, 0.470f)
        };

        static readonly Vector2[] SingleCutBody =
        {
            new Vector2(0f, 0.362f), new Vector2(0.040f, 0.360f), new Vector2(0.084f, 0.352f), new Vector2(0.116f, 0.363f), new Vector2(0.135f, 0.393f),
            new Vector2(0.137f, 0.432f), new Vector2(0.126f, 0.477f), new Vector2(0.115f, 0.517f), new Vector2(0.119f, 0.557f), new Vector2(0.140f, 0.605f),
            new Vector2(0.160f, 0.655f), new Vector2(0.166f, 0.700f), new Vector2(0.152f, 0.745f), new Vector2(0.115f, 0.775f), new Vector2(0.060f, 0.787f),
            new Vector2(0f, 0.790f), new Vector2(-0.060f, 0.787f), new Vector2(-0.115f, 0.775f), new Vector2(-0.152f, 0.745f), new Vector2(-0.166f, 0.700f),
            new Vector2(-0.160f, 0.655f), new Vector2(-0.140f, 0.605f), new Vector2(-0.120f, 0.560f), new Vector2(-0.113f, 0.520f), new Vector2(-0.119f, 0.480f),
            new Vector2(-0.126f, 0.445f), new Vector2(-0.121f, 0.414f), new Vector2(-0.106f, 0.398f), new Vector2(-0.089f, 0.406f), new Vector2(-0.073f, 0.430f),
            new Vector2(-0.052f, 0.445f), new Vector2(-0.028f, 0.440f), new Vector2(-0.020f, 0.400f)
        };

        static readonly Vector2[] SingleCutGuard =
        {
            new Vector2(-0.031f, 0.462f), new Vector2(-0.031f, 0.500f), new Vector2(-0.040f, 0.520f), new Vector2(-0.040f, 0.560f), new Vector2(-0.040f, 0.606f),
            new Vector2(-0.056f, 0.604f), new Vector2(-0.078f, 0.566f), new Vector2(-0.087f, 0.520f), new Vector2(-0.080f, 0.482f), new Vector2(-0.056f, 0.462f)
        };

        static readonly Vector2[] InLineHeadstock =
        {
            new Vector2(0.0215f, 0f), new Vector2(0.0235f, -0.012f), new Vector2(0.0330f, -0.024f), new Vector2(0.0355f, -0.040f), new Vector2(0.0250f, -0.100f),
            new Vector2(0.0130f, -0.160f), new Vector2(0.0080f, -0.184f), new Vector2(-0.0080f, -0.193f), new Vector2(-0.0260f, -0.182f), new Vector2(-0.0330f, -0.158f),
            new Vector2(-0.0270f, -0.128f), new Vector2(-0.0230f, -0.080f), new Vector2(-0.0220f, -0.030f), new Vector2(-0.0215f, 0f)
        };

        void SolidBody()
        {
            bool doubleCut = _kind == GuitarKind.DoubleCutElectric;
            List<Vector2> outline = Loop(doubleCut ? DoubleCutBody : SingleCutBody, 8, _size);
            float depth = doubleCut ? 0.045f : 0.050f;
            if (doubleCut)
            {
                Use(Plain, new Color(0.16f, 0.42f, 0.50f), 1f);
                RoundedPlate(outline, _top, depth, 0.008f);
                return;
            }
            Use(Burst, Color.white, 1f);
            FillAny(outline, 0.0025f, _top, Vector3.up);
            Use(Plain, Cream, 0.9f);
            Edge(outline, 0.0025f, _top, 1f, 0.0010f, _top, 1f);
            Edge(outline, 0.0010f, _top, 1f, 0f, _top - 0.0010f, 0f);
            Edge(outline, 0f, _top - 0.0010f, 0f, 0f, _top - 0.0060f, 0f);
            Use(Mahogany, Color.white, 1f);
            Edge(outline, 0f, _top - 0.0060f, 0f, 0f, _top - depth + 0.003f, 0f);
            Edge(outline, 0f, _top - depth + 0.003f, 0f, 0.003f, _top - depth, -1f);
            FillAny(outline, 0.003f, _top - depth, Vector3.down);
        }

        void DoubleCutParts()
        {
            float k = _size, at = _shape.ScaleLength, plate = _top + 0.0022f;
            Use(Plain, White, 0.8f);
            RoundedPlate(Loop(DoubleCutGuard, 6, k), plate, 0.0022f, 0.0008f);

            foreach ((float z, float turn) in new[] { (0.493f, 0f), (0.546f, 0f), (0.601f, -10f) })
            {
                _frame = new Pose(new Vector3(0f, plate, z * k), Quaternion.Euler(0f, turn, 0f));
                Use(Plain, Black, 0.9f);
                RoundedPlate(Pill(0.035f, 0.0088f), 0.0060f, 0.0060f, 0.0015f);
                Use(Metal, Chrome, 1f);
                for (int s = 1; s <= _shape.StringCount; s++) Disc(new Vector3(StringX(s, z * k / at), 0.0062f, 0f), 0.0024f, Vector3.up);
            }
            _frame = Pose.identity;

            foreach ((float x, float z) in new[] { (-0.082f, 0.615f), (-0.099f, 0.647f), (-0.116f, 0.679f) })
                Knob(new Vector3(x * k, plate, z * k), 0.0112f, 0.0125f, White);
            Use(Plain, White, 0.8f);
            Rod(new Vector3(-0.072f * k, plate, 0.578f * k), new Vector3(-0.076f * k, plate + 0.013f, 0.582f * k), 0.0026f);

            Use(Metal, Chrome * 0.72f, 1f);
            Box(new Vector3(0f, _top + 0.0015f, at + 0.009f), new Vector3(0.041f, 0.0015f, 0.018f));
            Use(Metal, Chrome, 1f);
            for (int s = 1; s <= _shape.StringCount; s++)
                Box(new Vector3(StringX(s, 1f), _top + 0.0085f, at + 0.0060f), new Vector3(0.0046f, 0.0080f, 0.0075f));
            // The vibrato arm rests beside the knobs.
            Vector3 socket = new Vector3(-0.034f, _top + 0.004f, at + 0.002f), bend = new Vector3(-0.050f, _top + 0.026f, at + 0.002f);
            Rod(socket, bend, 0.0022f);
            Ball(bend, Vector3.one * 0.0022f);
            Vector3 tip = new Vector3(-0.076f, _top + 0.034f, at - 0.115f * k);
            Rod(bend, tip, 0.0022f);
            Use(Plain, White, 0.8f);
            Rod(tip, tip + (tip - bend).normalized * 0.018f, 0.0036f);

            Use(Metal, Chrome, 1f);
            _frame = new Pose(new Vector3(-0.112f * k, _top, 0.742f * k), Quaternion.Euler(0f, 35f, 0f));
            RoundedPlate(Pill(0.022f, 0.012f), 0.0015f, 0.0015f, 0.0006f);
            Use(Plain, Black, 0.3f);
            Disc(new Vector3(0f, 0.0017f, 0f), 0.0055f, Vector3.up);
            _frame = Pose.identity;
        }

        void SingleCutParts()
        {
            float k = _size, at = _shape.ScaleLength;
            Use(Plain, Cream, 0.8f);
            RoundedPlate(Loop(SingleCutGuard, 6, k), _top + 0.0085f, 0.0022f, 0.0008f);

            foreach (float z in new[] { 0.480f, 0.583f })
            {
                _frame = new Pose(new Vector3(0f, _top, z * k), Quaternion.identity);
                Use(Plain, Cream, 0.8f);
                RoundedPlate(Rounded(0.0445f, 0.0225f, 0.004f), 0.0050f, 0.0050f, 0.0012f);
                Use(Metal, Chrome, 1f);
                RoundedPlate(Rounded(0.0345f, 0.0185f, 0.003f), 0.0110f, 0.0060f, 0.0014f);
                Use(Plain, new Color(0.25f, 0.25f, 0.25f), 0.8f);
                for (int s = 1; s <= _shape.StringCount; s++) Disc(new Vector3(StringX(s, z * k / at), 0.0112f, -0.0095f), 0.0022f, Vector3.up);
            }
            _frame = Pose.identity;

            foreach ((float x, float z) in new[] { (-0.084f, 0.655f), (-0.124f, 0.640f), (-0.092f, 0.712f), (-0.132f, 0.697f) })
                Knob(new Vector3(x * k, _top, z * k), 0.0125f, 0.0135f, new Color(0.80f, 0.47f, 0.12f));

            Use(Plain, Cream, 0.8f);
            var toggle = new Vector3(0.098f * k, _top, 0.402f * k);
            Rod(toggle, toggle + Vector3.up * 0.0012f, 0.0165f);
            Use(Metal, Chrome, 1f);
            Rod(toggle, toggle + Vector3.up * 0.0050f, 0.0058f);
            Use(Plain, Cream, 0.8f);
            Rod(toggle + Vector3.up * 0.0050f, toggle + new Vector3(0.004f, 0.0170f, 0.002f), 0.0030f);

            Use(Metal, Chrome, 1f);
            foreach (int side in new[] { -1, 1 })
            {
                Rod(new Vector3(side * 0.037f, _top, at + 0.001f), new Vector3(side * 0.037f, _top + 0.0110f, at + 0.001f), 0.0050f);
                Rod(new Vector3(side * 0.041f, _top, at + TailpieceBehindBridge * k), new Vector3(side * 0.041f, _top + 0.0150f, at + TailpieceBehindBridge * k), 0.0065f);
            }
            _frame = new Pose(new Vector3(0f, 0f, at + 0.001f), Quaternion.identity);
            RoundedPlate(Pill(0.043f, 0.0060f), StringAtBridge - 0.0040f, 0.0070f, 0.0010f);
            for (int s = 1; s <= _shape.StringCount; s++)
                Box(new Vector3(StringX(s, 1f), StringAtBridge - 0.0022f, 0f), new Vector3(0.0032f, 0.0020f, 0.0028f));
            _frame = new Pose(new Vector3(0f, 0f, at + TailpieceBehindBridge * k), Quaternion.identity);
            RoundedPlate(Pill(0.048f, 0.0075f), _top + 0.0135f, 0.0085f, 0.0030f);
            _frame = Pose.identity;
        }

        void SixInLineHeadstock()
        {
            _frame = FlatHeadstockFrame;
            Use(Maple, Color.white, 0.8f);
            RoundedPlate(Loop(InLineHeadstock, 7, 1f, open: true), 0f, 0.0140f, 0.0012f);
            for (int s = 1; s <= _shape.StringCount; s++)
            {
                Vector3 post = Post(s);
                Use(Metal, Chrome, 1f);
                Rod(post, post + Vector3.up * 0.0014f, 0.0052f);
                Rod(post, post + Vector3.up * 0.0125f, 0.0030f);
                float y = -0.0100f;
                Rod(new Vector3(post.x + 0.008f, y, post.z), new Vector3(post.x + 0.0235f, y, post.z), 0.0021f);
                Ball(new Vector3(post.x + 0.0300f, y, post.z), new Vector3(0.0078f, 0.0036f, 0.0088f));
            }
            _frame = Pose.identity;
        }

        /// <summary>A classical headstock: strings wind onto rollers that cross two long slots.</summary>
        void Rollers()
        {
            foreach (int side in new[] { -1, 1 })
            {
                Use(Plain, new Color(0.02f, 0.012f, 0.008f), 0f);
                _frame = HeadstockFrame;
                var slot = new List<Vector2>();
                foreach (Vector2 p in Pill(0.056f, 0.0075f)) slot.Add(new Vector2(p.y + side * 0.0165f, p.x - 0.095f));
                FillAny(slot, 0f, 0.0004f, Vector3.up);
                for (int row = 0; row < 3; row++)
                {
                    float z = -Mathf.Lerp(0.055f, 0.135f, row / 2f);
                    Use(Plain, Bone, 0.7f);
                    Rod(new Vector3(side * 0.0092f, 0f, z), new Vector3(side * 0.0238f, 0f, z), 0.0042f);
                    Use(Metal, new Color(0.88f, 0.70f, 0.38f), 1f);
                    Rod(new Vector3(side * 0.0360f, -0.0075f, z), new Vector3(side * 0.0460f, -0.0120f, z), 0.0020f);
                    Use(Plain, Pearl, 1f);
                    Ball(new Vector3(side * 0.0520f, -0.0145f, z), new Vector3(0.0075f, 0.0035f, 0.0090f));
                }
            }
        }

        /// <summary>Where a string winds onto its roller. The outer strings take the rollers nearest the nut.</summary>
        Vector3 RollerAt(int s)
        {
            float row = (s <= 3 ? s - 1 : _shape.StringCount - s) / 2f;
            return new Vector3((s <= 3 ? -1f : 1f) * Mathf.Lerp(0.0205f, 0.0125f, row), 0f, -Mathf.Lerp(0.055f, 0.135f, row));
        }

        void BlockInlay(int fret)
        {
            Use(Plain, Pearl, 1f);
            float z0 = _shape.FretDistance(fret - 1), z1 = _shape.FretDistance(fret), gap = (z1 - z0) * 0.2f;
            float near = BoardHalf(z0) * 0.72f, far = BoardHalf(z1) * 0.52f;
            const float y = 0.00015f;
            Quad(new Vector3(-near, y, z0 + gap), new Vector3(near, y, z0 + gap), new Vector3(far, y, z1 - gap), new Vector3(-far, y, z1 - gap), Vector3.up);
        }

        void Knob(Vector3 at, float radius, float height, Color color)
        {
            _frame = new Pose(at, Quaternion.identity);
            Use(Plain, color, 0.9f);
            List<Vector2> round = Circle(radius);
            Edge(round, 0f, 0f, 0f, 0.0012f, height * 0.45f, 0.2f);
            Edge(round, 0.0012f, height * 0.45f, 0f, 0.0018f, height - 0.0012f, 0f);
            Edge(round, 0.0018f, height - 0.0012f, 0.2f, 0.0032f, height, 1f);
            FillAny(round, 0.0032f, height, Vector3.up);
            Use(Plain, Black, 0.5f);
            Box(new Vector3(0f, height + 0.0001f, -radius * 0.42f), new Vector3(0.0004f, 0.0001f, radius * 0.22f));
            _frame = Pose.identity;
        }

        /// <summary>A flat piece with softened edges.</summary>
        void RoundedPlate(List<Vector2> outline, float top, float depth, float round)
        {
            const int steps = 4;
            FillAny(outline, round, top, Vector3.up);
            for (int i = 0; i < steps; i++)
            {
                float a = Mathf.PI * 0.5f * i / steps, b = Mathf.PI * 0.5f * (i + 1) / steps;
                Edge(outline, round * (1f - Mathf.Sin(a)), top - round * (1f - Mathf.Cos(a)), 1f - i / (float)steps,
                    round * (1f - Mathf.Sin(b)), top - round * (1f - Mathf.Cos(b)), 1f - (i + 1) / (float)steps);
            }
            float back = Mathf.Min(round, depth * 0.4f);
            Edge(outline, 0f, top - round, 0f, 0f, top - depth + back, 0f);
            Edge(outline, 0f, top - depth + back, 0f, back, top - depth, -1f);
            FillAny(outline, back, top - depth, Vector3.down);
        }

        /// <summary>A smooth closed curve through points. An open one keeps a straight line between its last point and its first.</summary>
        static List<Vector2> Loop(Vector2[] points, int perPoint, float size, bool open = false)
        {
            int n = points.Length;
            Vector2 At(int i) => open ? points[Mathf.Clamp(i, 0, n - 1)] : points[(i + n) % n];
            var loop = new List<Vector2>();
            for (int i = 0; i < (open ? n - 1 : n); i++)
            {
                Vector2 a = At(i - 1), b = At(i), c = At(i + 1), d = At(i + 2);
                for (int j = 0; j < perPoint; j++)
                {
                    float t = j / (float)perPoint;
                    loop.Add(0.5f * size * (2f * b + (c - a) * t + (2f * a - 5f * b + 4f * c - d) * (t * t) + (3f * b - a - 3f * c + d) * (t * t * t)));
                }
            }
            if (!open) return loop;
            // Points crowded into the two sharp corners would fold over when the edge is rounded.
            Vector2 first = points[0] * size, last = points[n - 1] * size;
            loop.RemoveAll(p => Vector2.Distance(p, first) < 0.003f || Vector2.Distance(p, last) < 0.003f);
            loop.Insert(0, first);
            loop.Add(last);
            return loop;
        }

        static List<Vector2> Circle(float radius) => Rounded(radius, radius, radius);
        static List<Vector2> Pill(float halfLength, float halfWidth) => Rounded(halfLength, halfWidth, halfWidth);

        static List<Vector2> Rounded(float halfX, float halfY, float corner)
        {
            var loop = new List<Vector2>();
            const int steps = 8;
            for (int quarter = 0; quarter < 4; quarter++)
            {
                var middle = new Vector2(quarter is 0 or 3 ? halfX - corner : corner - halfX, quarter < 2 ? halfY - corner : corner - halfY);
                for (int i = 0; i <= steps; i++)
                {
                    float a = (quarter + i / (float)steps) * Mathf.PI * 0.5f;
                    Vector2 p = middle + new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * corner;
                    if (loop.Count == 0 || (loop[loop.Count - 1] - p).sqrMagnitude > 1e-12f && (loop[0] - p).sqrMagnitude > 1e-12f) loop.Add(p);
                }
            }
            return loop;
        }

        /// <summary>Fills an outline of any shape, including ones with horns, by cutting off one corner at a time.</summary>
        void FillAny(List<Vector2> loop, float inset, float y, Vector3 normal)
        {
            var points = new List<Vector2>();
            float area = 0f;
            for (int i = 0; i < loop.Count; i++) points.Add(loop[i] - Outward(loop, i) * inset);
            for (int i = 0; i < points.Count; i++) area += Cross(points[i], points[(i + 1) % points.Count]);
            if (area < 0f) points.Reverse();

            while (points.Count >= 3)
            {
                int best = -1;
                for (int i = 0; i < points.Count && best < 0; i++)
                {
                    Vector2 a = points[(i + points.Count - 1) % points.Count], b = points[i], c = points[(i + 1) % points.Count];
                    if (Cross(b - a, c - b) < 0f) continue;
                    bool clear = true;
                    foreach (Vector2 p in points)
                        if (p != a && p != b && p != c && Cross(b - a, p - a) >= 0f && Cross(c - b, p - b) >= 0f && Cross(a - c, p - c) >= 0f)
                        {
                            clear = false;
                            break;
                        }
                    if (clear) best = i;
                }
                if (best < 0) throw new System.InvalidOperationException("This outline crosses itself");
                Vector2 from = points[(best + points.Count - 1) % points.Count], at = points[best], to = points[(best + 1) % points.Count];
                Triangle(new Vector3(from.x, y, from.y), new Vector3(at.x, y, at.y), new Vector3(to.x, y, to.y), normal, normal, normal);
                points.RemoveAt(best);
            }
        }

        static float Cross(Vector2 a, Vector2 b) => a.x * b.y - a.y * b.x;
    }
}
#endif
