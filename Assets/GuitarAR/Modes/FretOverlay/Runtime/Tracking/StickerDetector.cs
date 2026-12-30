using System;
using System.Collections.Generic;
using Unity.Burst;
using Unity.Collections;
using Unity.Jobs;
using Unity.Mathematics;
using UnityEngine;

namespace GuitarAR.Modes.FretOverlay
{
    /// <summary>
    /// A sticker found in a camera image. Corners are in pixels with y up, in the order bottom left,
    /// bottom right, top right, top left of the sticker as printed.
    /// </summary>
    public struct StickerSighting
    {
        public int Id;
        public double2 Corner0, Corner1, Corner2, Corner3;

        public double2 this[int i]
        {
            get => i == 0 ? Corner0 : i == 1 ? Corner1 : i == 2 ? Corner2 : Corner3;
            set
            {
                if (i == 0) Corner0 = value;
                else if (i == 1) Corner1 = value;
                else if (i == 2) Corner2 = value;
                else Corner3 = value;
            }
        }
    }

    /// <summary>
    /// Finds the printed stickers in a camera image, on a worker thread.
    ///
    /// Dark regions are found at half resolution, which is quick. Each edge of a likely square is then
    /// measured at full resolution to a fraction of a pixel, because every bit of corner error is
    /// magnified along the length of the neck.
    /// </summary>
    public sealed class StickerDetector : IDisposable
    {
        readonly int _width, _height;
        NativeArray<Color32> _pixels;
        NativeArray<byte> _half;
        NativeArray<int> _sums, _labels, _counts;
        NativeArray<ushort> _codes;
        NativeList<int2> _edge;
        NativeList<StickerSighting> _found;
        NativeArray<int> _mirrored;
        NativeList<int4> _areas;
        JobHandle _handle;

        public bool Busy { get; private set; }

        /// <summary>Set when stickers were seen mirrored, which means that the image's rows are upside down.</summary>
        public bool SawMirrored => _mirrored[0] > 0;

        public int Width => _width;
        public int Height => _height;

        public StickerDetector(int width, int height)
        {
            _width = width & ~1;
            _height = height & ~1;
            int half = _width / 2 * (_height / 2);
            _pixels = new NativeArray<Color32>(_width * _height, Allocator.Persistent);
            _half = new NativeArray<byte>(half, Allocator.Persistent);
            _sums = new NativeArray<int>((_width / 2 + 1) * (_height / 2 + 1), Allocator.Persistent);
            _labels = new NativeArray<int>(half, Allocator.Persistent);
            _counts = new NativeArray<int>(half, Allocator.Persistent);
            _codes = new NativeArray<ushort>(StickerCode.Codes, Allocator.Persistent);
            _edge = new NativeList<int2>(4096, Allocator.Persistent);
            _found = new NativeList<StickerSighting>(8, Allocator.Persistent);
            _mirrored = new NativeArray<int>(1, Allocator.Persistent);
            _areas = new NativeList<int4>(8, Allocator.Persistent);
        }

        /// <summary>Put the image here before calling <see cref="Begin"/>, and leave it alone while <see cref="Busy"/>.</summary>
        public NativeArray<Color32> Pixels => _pixels;

        /// <summary>Starts looking. Rows run bottom to top unless <paramref name="flipRows"/> is set.</summary>
        /// <param name="areas">Where to look, in pixels with y up. Searches the whole image if null or empty.</param>
        public void Begin(bool flipRows, IReadOnlyList<RectInt> areas = null)
        {
            if (Busy) throw new InvalidOperationException("The previous image is still being searched");
            Busy = true;
            _areas.Clear();
            if (areas != null)
                foreach (RectInt area in areas)
                {
                    int2 from = math.max(0, new int2(area.xMin, area.yMin) / 2);
                    int2 to = math.min(new int2(_width, _height) / 2, new int2(area.xMax, area.yMax) / 2);
                    if (math.all(to - from > 8)) _areas.Add(new int4(from, to - from));
                }
            if (_areas.Length == 0) _areas.Add(new int4(0, 0, _width / 2, _height / 2));
            _handle = new FindJob
            {
                Width = _width, Height = _height, FlipRows = flipRows, Pixels = _pixels, Half = _half,
                Sums = _sums, Labels = _labels, Counts = _counts, Codes = _codes, Edge = _edge, Found = _found,
                Mirrored = _mirrored, Areas = _areas
            }.Schedule();
            JobHandle.ScheduleBatchedJobs();
        }

        /// <summary>Collects the result once it is ready. The list is reused by the next search.</summary>
        public bool TryFinish(out NativeList<StickerSighting> found, bool wait = false)
        {
            found = _found;
            if (!Busy || !wait && !_handle.IsCompleted) return false;
            _handle.Complete();
            Busy = false;
            return true;
        }

        public void Dispose()
        {
            _handle.Complete();
            _pixels.Dispose();
            _half.Dispose();
            _sums.Dispose();
            _labels.Dispose();
            _counts.Dispose();
            _codes.Dispose();
            _edge.Dispose();
            _found.Dispose();
            _mirrored.Dispose();
            _areas.Dispose();
        }

        // Every index is kept inside its array by the loops themselves, and the checks would double the time.
        [BurstCompile(DisableSafetyChecks = true)]
        struct FindJob : IJob
        {
            const int Window = 14;          // Half the width of the area that "dark" is judged against
            const int DarkerBy = 8;         // Grey levels
            const float MinSide = 9f;       // Half-resolution pixels
            const float MinContrast = 28f;  // Grey levels between the black and white of a sticker

            public int Width, Height;
            public bool FlipRows;
            [ReadOnly] public NativeArray<Color32> Pixels;
            public NativeArray<byte> Half;
            public NativeArray<int> Sums, Labels, Counts;
            [ReadOnly] public NativeArray<ushort> Codes;
            public NativeList<int2> Edge;
            public NativeList<StickerSighting> Found;
            public NativeArray<int> Mirrored;
            [ReadOnly] public NativeList<int4> Areas;

            // The area being searched, in half-resolution pixels.
            int W, H;
            int2 _origin;

            public void Execute()
            {
                Found.Clear();
                Mirrored[0] = 0;
                for (int i = 0; i < Areas.Length; i++)
                {
                    _origin = Areas[i].xy;
                    W = Areas[i].z;
                    H = Areas[i].w;
                    Search();
                }
            }

            void Search()
            {
                Shrink();
                LabelDarkRegions();
                CollectEdges();
                int start = 0;
                while (start < Edge.Length)
                {
                    int label = LabelOf(start), end = start + 1;
                    while (end < Edge.Length && LabelOf(end) == label) end++;
                    if (end - start >= MinSide * 4 && end - start < 4000) Examine(start, end - start);
                    start = end;
                }
            }

            int LabelOf(int edge) => Labels[Edge[edge].y * W + Edge[edge].x];

            int Row(int y) => (FlipRows ? Height - 1 - y : y) * Width;

            // Green alone is close enough to brightness, and is the sharpest channel of a camera.
            int Grey(int i) => Pixels[i].g;

            void Shrink()
            {
                for (int y = 0; y < H; y++)
                {
                    int lower = Row((_origin.y + y) * 2) + _origin.x * 2, upper = Row((_origin.y + y) * 2 + 1) + _origin.x * 2;
                    for (int x = 0; x < W; x++)
                        Half[y * W + x] = (byte)((Grey(lower + x * 2) + Grey(lower + x * 2 + 1) + Grey(upper + x * 2) + Grey(upper + x * 2 + 1) + 2) >> 2);
                }
            }

            /// <summary>Marks pixels darker than their surroundings, and joins neighbours into regions.</summary>
            void LabelDarkRegions()
            {
                int stride = W + 1;
                for (int x = 0; x <= W; x++) Sums[x] = 0;
                for (int y = 0; y < H; y++)
                {
                    int row = 0;
                    Sums[(y + 1) * stride] = 0;
                    for (int x = 0; x < W; x++)
                    {
                        row += Half[y * W + x];
                        Sums[(y + 1) * stride + x + 1] = Sums[y * stride + x + 1] + row;
                    }
                }

                for (int y = 0; y < H; y++)
                {
                    int y0 = math.max(0, y - Window), y1 = math.min(H, y + Window + 1);
                    for (int x = 0; x < W; x++)
                    {
                        int x0 = math.max(0, x - Window), x1 = math.min(W, x + Window + 1);
                        int sum = Sums[y1 * stride + x1] - Sums[y0 * stride + x1] - Sums[y1 * stride + x0] + Sums[y0 * stride + x0];
                        int i = y * W + x;
                        bool dark = (Half[i] + DarkerBy) * ((x1 - x0) * (y1 - y0)) < sum;
                        Labels[i] = dark ? i : -1;
                        if (!dark) continue;
                        if (x > 0 && Labels[i - 1] >= 0) Join(i, i - 1);
                        if (y > 0 && Labels[i - W] >= 0) Join(i, i - W);
                    }
                }
            }

            int Root(int i)
            {
                while (Labels[i] != i)
                {
                    Labels[i] = Labels[Labels[i]];
                    i = Labels[i];
                }
                return i;
            }

            void Join(int a, int b)
            {
                a = Root(a);
                b = Root(b);
                if (a < b) Labels[b] = a;
                else Labels[a] = b;
            }

            bool IsEdge(int x, int y) =>
                x > 0 && y > 0 && x < W - 1 && y < H - 1 &&
                (Labels[y * W + x - 1] < 0 || Labels[y * W + x + 1] < 0 || Labels[(y - 1) * W + x] < 0 || Labels[(y + 1) * W + x] < 0);

            /// <summary>Lists the edge pixels of every region, grouped by region.</summary>
            void CollectEdges()
            {
                for (int i = 0; i < W * H; i++) Counts[i] = 0;
                int total = 0;
                for (int y = 0; y < H; y++)
                    for (int x = 0; x < W; x++)
                    {
                        int i = y * W + x;
                        if (Labels[i] < 0) continue;
                        Labels[i] = Root(i);
                        if (!IsEdge(x, y)) continue;
                        Counts[Labels[i]]++;
                        total++;
                    }

                Edge.ResizeUninitialized(total);
                // Turn the counts into the end of each group, then fill the groups backwards.
                int end = 0;
                for (int i = 0; i < W * H; i++)
                {
                    if (Counts[i] == 0) continue;
                    end += Counts[i];
                    Counts[i] = end;
                }
                for (int y = H - 1; y >= 0; y--)
                    for (int x = W - 1; x >= 0; x--)
                    {
                        int i = y * W + x;
                        if (Labels[i] >= 0 && IsEdge(x, y)) Edge[--Counts[Labels[i]]] = new int2(x, y);
                    }
            }

            void Examine(int start, int count)
            {
                float2 middle = 0;
                for (int i = 0; i < count; i++) middle += Edge[start + i];
                middle /= count;

                // The point farthest from the middle is a corner, and so is the one farthest from that.
                float2 a = Farthest(start, count, middle), c = Farthest(start, count, a);
                float2 across = c - a;
                float diagonal = math.length(across);
                if (diagonal < MinSide) return;
                float most = 0, least = 0;
                float2 b = a, d = a;
                for (int i = 0; i < count; i++)
                {
                    float2 p = Edge[start + i];
                    float side = Cross(across, p - a) / diagonal;
                    if (side < least) { least = side; b = p; }
                    if (side > most) { most = side; d = p; }
                }
                if (most < 2f || least > -2f) return;

                // Anticlockwise: a, b, c, d.
                float2x4 q = new float2x4(a, b, c, d);
                float shortest = float.MaxValue;
                for (int i = 0; i < 4; i++)
                {
                    float2 edge = q[(i + 1) & 3] - q[i];
                    shortest = math.min(shortest, math.length(edge));
                    if (Cross(edge, q[(i + 2) & 3] - q[(i + 1) & 3]) <= 0) return;
                }
                if (shortest < MinSide * 0.45f || Coverage(start, count, q) < 0.7f) return;

                // Full resolution, with pixel centres at a half.
                double2x4 corners = default;
                for (int i = 0; i < 4; i++) corners[i] = (double2)(q[i] + _origin + 0.5f) * 2.0;
                if (!Sharpen(ref corners, 4) || !Sharpen(ref corners, 2)) return;
                Read(corners);
            }

            float2 Farthest(int start, int count, float2 from)
            {
                float best = -1;
                float2 result = from;
                for (int i = 0; i < count; i++)
                {
                    float2 p = Edge[start + i];
                    float distance = math.distancesq(p, from);
                    if (distance <= best) continue;
                    best = distance;
                    result = p;
                }
                return result;
            }

            /// <summary>The share of the square's outline that really has edge pixels on it.</summary>
            float Coverage(int start, int count, float2x4 q)
            {
                float outline = 0;
                int near = 0;
                for (int e = 0; e < 4; e++)
                {
                    float2 from = q[e], along = q[(e + 1) & 3] - from;
                    float length = math.length(along);
                    along /= length;
                    // A slanted line of pixels has as many pixels as its longer axis.
                    outline += length * math.cmax(math.abs(along));
                    for (int i = 0; i < count; i++)
                    {
                        float2 p = (float2)Edge[start + i] - from;
                        float t = math.dot(p, along);
                        if (t >= 0 && t < length && math.abs(Cross(along, p)) < 1.2f) near++;
                    }
                }
                return near / outline;
            }

            /// <summary>Moves each side onto the strongest dark-to-light step near it, then intersects the sides.</summary>
            bool Sharpen(ref double2x4 corners, int reach)
            {
                double2x4 points = default, directions = default;
                for (int e = 0; e < 4; e++)
                {
                    double2 from = corners[e], along = corners[(e + 1) & 3] - from;
                    double length = math.length(along);
                    if (length < MinSide * 0.8) return false;
                    along /= length;
                    double2 outward = new double2(along.y, -along.x);
                    int samples = math.clamp((int)(length * 0.8), 8, 64);

                    double sw = 0;
                    double2 sum = 0;
                    double xx = 0, xy = 0, yy = 0;
                    for (int s = 0; s < samples; s++)
                    {
                        double2 p = from + along * length * (0.1 + 0.8 * (s + 0.5) / samples);
                        double best = 0;
                        int bestAt = 0;
                        for (int t = -reach; t <= reach; t++)
                        {
                            double step = Step(p, outward, t);
                            if (step <= best) continue;
                            best = step;
                            bestAt = t;
                        }
                        if (best < 6) continue;
                        double weight = 0, offset = 0;
                        for (int t = bestAt - 2; t <= bestAt + 2; t++)
                        {
                            double step = math.max(0, Step(p, outward, t));
                            weight += step;
                            offset += step * t;
                        }
                        p += outward * (offset / weight);
                        sw += 1;
                        sum += p;
                        xx += p.x * p.x;
                        xy += p.x * p.y;
                        yy += p.y * p.y;
                    }
                    if (sw < samples * 0.6) return false;
                    double2 mean = sum / sw;
                    xx = xx / sw - mean.x * mean.x;
                    xy = xy / sw - mean.x * mean.y;
                    yy = yy / sw - mean.y * mean.y;
                    double angle = 0.5 * math.atan2(2 * xy, xx - yy);
                    points[e] = mean;
                    directions[e] = new double2(math.cos(angle), math.sin(angle));
                }

                for (int i = 0; i < 4; i++)
                {
                    int before = (i + 3) & 3;
                    double cross = Cross(directions[before], directions[i]);
                    if (math.abs(cross) < 0.05) return false;
                    double t = Cross(points[i] - points[before], directions[i]) / cross;
                    double2 corner = points[before] + directions[before] * t;
                    if (math.distance(corner, corners[i]) > 6) return false;
                    corners[i] = corner;
                }
                return true;
            }

            double Step(double2 p, double2 outward, int t) =>
                Sample(p + outward * (t + 0.5)) - Sample(p + outward * (t - 0.5));

            double Sample(double2 p)
            {
                p -= 0.5;
                int2 i = (int2)math.floor(p);
                if (i.x < 0 || i.y < 0 || i.x >= Width - 1 || i.y >= Height - 1) return 0;
                double2 f = p - i;
                int lower = Row(i.y) + i.x, upper = Row(i.y + 1) + i.x;
                return math.lerp(math.lerp((double)Grey(lower), Grey(lower + 1), f.x),
                    math.lerp((double)Grey(upper), Grey(upper + 1), f.x), f.y);
            }

            /// <summary>Reads the pattern through the perspective of the four corners.</summary>
            void Read(double2x4 q)
            {
                // Maps the unit square onto the corners (Heckbert).
                double2 d1 = q[1] - q[2], d2 = q[3] - q[2], s = q[0] - q[1] + q[2] - q[3];
                double det = Cross(d1, d2);
                if (math.abs(det) < 1e-6) return;
                double g = Cross(s, d2) / det, h = Cross(d1, s) / det;
                double2 du = q[1] - q[0] + g * q[1], dv = q[3] - q[0] + h * q[3], origin = q[0];

                double white = 0, black = 0, lightestBorder = 0;
                for (int i = 0; i < StickerCode.Cells; i++)
                    for (int side = 0; side < 4; side++)
                    {
                        white += Cell(side, i, -0.6, origin, du, dv, g, h) / (4 * StickerCode.Cells);
                        double inside = Cell(side, i, 0.5, origin, du, dv, g, h);
                        black += inside / (4 * StickerCode.Cells);
                        lightestBorder = math.max(lightestBorder, inside);
                    }
                if (white - black < MinContrast) return;
                double threshold = (white + black) * 0.5;
                if (lightestBorder > threshold) return;

                int code = 0;
                for (int row = 0; row < 4; row++)
                    for (int column = 0; column < 4; column++)
                        if (At(column + 1.5, 4.5 - row, origin, du, dv, g, h) > threshold) code |= 1 << (row * 4 + column);

                for (int id = 0; id < Codes.Length; id++)
                {
                    ushort turned = Codes[id];
                    for (int turn = 0; turn < 4; turn++)
                    {
                        if (turned == code)
                        {
                            // The sticker's own bottom left moves one corner clockwise with each turn.
                            var sighting = new StickerSighting { Id = id };
                            for (int i = 0; i < 4; i++) sighting[i] = q[(i + 4 - turn) & 3];
                            // Areas can overlap when stickers are close together.
                            for (int i = 0; i < Found.Length; i++)
                                if (Found[i].Id == id && math.distance(Found[i][0], sighting[0]) < 2) return;
                            Found.Add(sighting);
                            return;
                        }
                        if (StickerCode.Mirror(turned) == code) Mirrored[0]++;
                        turned = StickerCode.Turn(turned);
                    }
                }
            }

            /// <summary>A cell along one side of the square, <paramref name="depth"/> cells in from its edge.</summary>
            double Cell(int side, int i, double depth, double2 origin, double2 du, double2 dv, double g, double h)
            {
                double along = i + 0.5;
                double far = StickerCode.Cells - depth;
                return side == 0 ? At(along, depth, origin, du, dv, g, h)
                    : side == 1 ? At(far, along, origin, du, dv, g, h)
                    : side == 2 ? At(along, far, origin, du, dv, g, h)
                    : At(depth, along, origin, du, dv, g, h);
            }

            double At(double x, double y, double2 origin, double2 du, double2 dv, double g, double h)
            {
                double sum = 0;
                for (int i = 0; i < 5; i++)
                {
                    double2 cell = new double2(x, y) + 0.2 * new double2(i == 1 ? 1 : i == 2 ? -1 : 0, i == 3 ? 1 : i == 4 ? -1 : 0);
                    double2 uv = cell / StickerCode.Cells;
                    sum += Sample((origin + du * uv.x + dv * uv.y) / (1 + g * uv.x + h * uv.y));
                }
                return sum / 5;
            }

            static float Cross(float2 a, float2 b) => a.x * b.y - a.y * b.x;
            static double Cross(double2 a, double2 b) => a.x * b.y - a.y * b.x;
        }
    }
}
