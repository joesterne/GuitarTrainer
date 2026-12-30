using System.Collections.Generic;
using Unity.Collections;
using Unity.Mathematics;

namespace GuitarAR.Modes.FretOverlay
{
    /// <summary>
    /// Where each sticker sits on the guitar, relative to one frame fixed to the guitar. The player can
    /// put them anywhere: the layout is learned by looking at them.
    /// </summary>
    public sealed class StickerLayout
    {
        public readonly Dictionary<int, Rigid> Stickers = new Dictionary<int, Rigid>();

        /// <summary>A corner of a sticker in its own frame: x right and y up as printed, z into the guitar.</summary>
        public static double3 Corner(int i)
        {
            const double half = StickerCode.Size * 0.5;
            return new double3(i == 1 || i == 2 ? half : -half, i >= 2 ? half : -half, 0);
        }

        /// <summary>Expresses the layout in another frame fixed to the guitar, such as the neck's.</summary>
        public void ChangeFrame(Rigid newFrameInOld)
        {
            Rigid toNew = newFrameInOld.Inverse();
            foreach (int id in new List<int>(Stickers.Keys)) Stickers[id] = toNew * Stickers[id];
        }

        /// <summary>
        /// Finds the pose of a single sticker. A small flat square has two poses that look nearly the
        /// same, so this returns both, best first. The costs are squared pixel errors.
        /// </summary>
        public static bool Locate(StickerSighting seen, CameraView view, PoseSolver.Workspace work,
            out Rigid best, out Rigid other, out double bestCost, out double otherCost)
        {
            var points = new List<Observation>(4);
            for (int i = 0; i < 4; i++) points.Add(new Observation { Point = Corner(i), Pixel = seen[i], View = view });

            // Start facing the camera, turned to match the way the bottom and left edges run.
            double2 right = seen.Corner1 - seen.Corner0 + seen.Corner2 - seen.Corner3;
            double2 middle = (seen.Corner0 + seen.Corner1 + seen.Corner2 + seen.Corner3) * 0.25;
            double size = math.max(math.length(right) * 0.5, math.distance(seen.Corner0, seen.Corner3));
            double depth = StickerCode.Size * view.Focal.x / size;
            double3 centre = new double3((middle - view.Centre) / view.Focal * depth, depth);
            double3x3 facing = Rigid.Turn(new double3(0, 0, math.atan2(right.y, right.x)));

            best = other = default;
            bestCost = otherCost = double.MaxValue;
            // Lean the start in four directions, so that both of the possible poses are reached.
            for (int start = 0; start < 4; start++)
            {
                double angle = math.PI_DBL * 0.5 * start;
                double3 lean = 0.7 * new double3(math.cos(angle), math.sin(angle), 0);
                Rigid pose = view.Pose * new Rigid(math.mul(Rigid.Turn(lean), facing), centre);
                if (!PoseSolver.Solve(ref pose, 0, points, 1, null, null, work, out double cost, out _, 15)) continue;
                // A sticker can't be seen from behind.
                if (math.dot(pose.Rotation.c2, pose.Position - view.Pose.Position) <= 0) continue;
                bool same = bestCost < double.MaxValue && Angle(pose, best) < 0.05;
                if (cost < bestCost)
                {
                    if (!same)
                    {
                        other = best;
                        otherCost = bestCost;
                    }
                    best = pose;
                    bestCost = cost;
                }
                else if (!same && cost < otherCost)
                {
                    other = pose;
                    otherCost = cost;
                }
            }
            return bestCost < 4 * 4;
        }

        static double Angle(Rigid a, Rigid b) =>
            math.length(Rigid.TurnOf(math.mul(a.Rotation, math.transpose(b.Rotation))));
    }

    /// <summary>
    /// Learns the layout from camera images that show two or more stickers together. It gathers views
    /// from different angles, then adjusts sticker and camera positions until all of them agree.
    /// </summary>
    public sealed class LayoutLearner
    {
        public const int ViewsWanted = 40;

        readonly struct View
        {
            public readonly CameraView Camera;
            public readonly StickerSighting[] Seen;
            public View(CameraView camera, StickerSighting[] seen) { Camera = camera; Seen = seen; }
        }

        readonly List<View> _views = new List<View>();
        readonly HashSet<int> _ids = new HashSet<int>();
        readonly PoseSolver.Workspace _work = new PoseSolver.Workspace();

        public int Views => _views.Count;
        public int StickersSeen => _ids.Count;
        public bool Ready => _views.Count >= ViewsWanted;

        public void Add(CameraView camera, NativeArray<StickerSighting> seen)
        {
            foreach (StickerSighting s in seen) _ids.Add(s.Id);
            if (seen.Length >= 2 && _views.Count < ViewsWanted * 3) _views.Add(new View(camera, seen.ToArray()));
        }

        /// <summary>
        /// Works out the layout, relative to the lowest-numbered sticker. <paramref name="pixelError"/>
        /// shows how well all views agree; more than about a pixel means that a sticker moved.
        /// </summary>
        public StickerLayout Solve(out double pixelError)
        {
            pixelError = 0;
            var layout = new StickerLayout();
            if (_ids.Count == 0) return layout;
            int first = int.MaxValue;
            foreach (int id in _ids) first = math.min(first, id);
            layout.Stickers[first] = Rigid.Identity;
            if (_ids.Count == 1) return layout;

            FirstGuess(layout, first);

            var guitar = new Rigid[_views.Count];
            var known = new bool[_views.Count];
            var points = new List<Observation>();
            for (int round = 0; round < 25; round++)
            {
                double squares = 0;
                int count = 0;
                for (int v = 0; v < _views.Count; v++)
                {
                    points.Clear();
                    foreach (StickerSighting s in _views[v].Seen)
                        if (layout.Stickers.TryGetValue(s.Id, out Rigid on)) AddCorners(points, s, on, _views[v].Camera);
                    if (points.Count < 8) continue;
                    if (!known[v] && !GuessGuitar(_views[v], layout, out guitar[v])) continue;
                    known[v] = PoseSolver.Solve(ref guitar[v], 0, points, 1, null, null, _work, out double cost, out _, round == 0 ? 15 : 3);
                    if (!known[v]) continue;
                    squares += cost;
                    count += points.Count;
                }
                pixelError = math.sqrt(squares / math.max(1, count));

                foreach (int id in _ids)
                {
                    if (id == first || !layout.Stickers.TryGetValue(id, out Rigid pose)) continue;
                    points.Clear();
                    for (int v = 0; v < _views.Count; v++)
                        if (known[v])
                            foreach (StickerSighting s in _views[v].Seen)
                                if (s.Id == id) AddCorners(points, s, Rigid.Identity, _views[v].Camera.In(guitar[v]));
                    if (points.Count > 0 && PoseSolver.Solve(ref pose, 0, points, 1, null, null, _work, out _, out _, 3))
                        layout.Stickers[id] = pose;
                }
            }
            return layout;
        }

        /// <summary>
        /// Places each sticker relative to one already placed. Each view offers up to four combinations,
        /// because of the two poses per sticker, and only the true one stays the same across views.
        /// </summary>
        void FirstGuess(StickerLayout layout, int first)
        {
            bool progress = true;
            while (progress && layout.Stickers.Count < _ids.Count)
            {
                progress = false;
                foreach (int id in _ids)
                {
                    if (layout.Stickers.ContainsKey(id)) continue;
                    var options = new List<Rigid>();
                    for (int v = 0; v < _views.Count; v += math.max(1, _views.Count / 20))
                        AddOptions(options, _views[v], layout, id);
                    if (options.Count == 0) continue;
                    layout.Stickers[id] = MostAgreed(options);
                    progress = true;
                }
            }
        }

        void AddOptions(List<Rigid> options, View view, StickerLayout layout, int id)
        {
            foreach (StickerSighting target in view.Seen)
            {
                if (target.Id != id || !StickerLayout.Locate(target, view.Camera, _work, out Rigid t0, out Rigid t1, out _, out double tc)) continue;
                foreach (StickerSighting placed in view.Seen)
                {
                    if (!layout.Stickers.TryGetValue(placed.Id, out Rigid on)) continue;
                    if (!StickerLayout.Locate(placed, view.Camera, _work, out Rigid p0, out Rigid p1, out _, out double pc)) continue;
                    options.Add(on * p0.Inverse() * t0);
                    if (tc < double.MaxValue) options.Add(on * p0.Inverse() * t1);
                    if (pc < double.MaxValue) options.Add(on * p1.Inverse() * t0);
                    if (pc < double.MaxValue && tc < double.MaxValue) options.Add(on * p1.Inverse() * t1);
                    return;
                }
            }
        }

        static Rigid MostAgreed(List<Rigid> options)
        {
            Rigid best = options[0];
            double bestScore = -1;
            foreach (Rigid a in options)
            {
                double score = 0;
                foreach (Rigid b in options)
                {
                    double far = math.distance(a.Position, b.Position) / 0.03;
                    double turned = math.length(Rigid.TurnOf(math.mul(a.Rotation, math.transpose(b.Rotation)))) / 0.1;
                    score += math.exp(-far * far - turned * turned);
                }
                if (score <= bestScore) continue;
                bestScore = score;
                best = a;
            }
            return best;
        }

        bool GuessGuitar(View view, StickerLayout layout, out Rigid guitar)
        {
            guitar = default;
            double best = double.MaxValue;
            var points = new List<Observation>();
            foreach (StickerSighting s in view.Seen)
                if (layout.Stickers.TryGetValue(s.Id, out Rigid on)) AddCorners(points, s, on, view.Camera);
            foreach (StickerSighting s in view.Seen)
            {
                if (!layout.Stickers.TryGetValue(s.Id, out Rigid on)) continue;
                if (!StickerLayout.Locate(s, view.Camera, _work, out Rigid a, out Rigid b, out _, out double other)) continue;
                for (int i = 0; i < (other < double.MaxValue ? 2 : 1); i++)
                {
                    Rigid pose = (i == 0 ? a : b) * on.Inverse();
                    if (!PoseSolver.Solve(ref pose, on.Position, points, 1, null, null, _work, out double cost, out _, 15) || cost >= best) continue;
                    best = cost;
                    guitar = pose;
                }
            }
            return best < double.MaxValue;
        }

        internal static void AddCorners(List<Observation> into, StickerSighting seen, Rigid sticker, CameraView view)
        {
            for (int i = 0; i < 4; i++)
                into.Add(new Observation { Point = sticker.Apply(StickerLayout.Corner(i)), Pixel = seen[i], View = view });
        }
    }
}
