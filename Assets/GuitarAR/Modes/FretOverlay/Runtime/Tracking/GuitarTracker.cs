using System;
using System.Collections.Generic;
using Unity.Collections;
using Unity.Mathematics;
using UnityEngine;

namespace GuitarAR.Modes.FretOverlay
{
    /// <summary>
    /// Follows the guitar through the stickers on it.
    ///
    /// This is an extended Kalman filter over the guitar's pose and velocity. Each image is weighed
    /// against what is already known, by how much the visible stickers can really say. One small sticker
    /// is good at position but poor at tilt, and tilt error grows along the neck, so tilt is averaged
    /// over longer whenever only one is in view. Knowing the velocity keeps that averaging from lagging
    /// behind a swaying player, and bridges the time between taking a picture and showing the result.
    /// </summary>
    public sealed class GuitarTracker
    {
        /// <summary>How far a measured corner is typically off, in pixels.</summary>
        public double PixelNoise = 0.2;
        /// <summary>How far off the headset's idea of its own position is from picture to picture, in metres and radians.</summary>
        public double HeadNoise = 0.0002, HeadTurnNoise = 0.0003;
        /// <summary>How suddenly a held guitar changes speed: metres and radians per second, gained over one second.</summary>
        public double Push = 0.025, Twist = 0.12;
        /// <summary>Seconds for a movement to die out when nothing keeps it going.</summary>
        public double Momentum = 1;
        /// <summary>Seconds without a sticker before the guitar counts as lost.</summary>
        public const double Patience = 1.5;

        const double Surprise = 3;       // Squared error per measurement that means "it moved in a way I didn't expect"
        const double WorstPixels = 3;    // Beyond this, the image does not fit the layout at all
        const int WorstRun = 5;
        const double LongestLead = 0.08;

        readonly PoseSolver.Workspace _work = new PoseSolver.Workspace();
        // Covariance of pose, of velocity, and between velocity (rows) and pose (columns).
        readonly double[,] _pp = new double[6, 6], _vv = new double[6, 6], _vp = new double[6, 6];
        readonly double[,] _prior = new double[6, 6], _information = new double[6, 6], _after = new double[6, 6];
        readonly double[,] _poseGain = new double[6, 6], _velocityGain = new double[6, 6];
        readonly double[,] _drop = new double[6, 6], _scratch = new double[6, 6];
        readonly double[] _velocity = new double[6];
        readonly List<Observation> _points = new List<Observation>();
        Rigid _pose;
        double _lastTime, _lastSeen;
        int _badRun, _misses, _undecided;

        public StickerLayout Layout { get; private set; } = new StickerLayout();

        /// <summary>The point on the guitar where accuracy matters most, in the layout's frame.</summary>
        public double3 Pivot { get; private set; }

        public bool IsTracking { get; private set; }

        /// <summary>World pose of the layout's frame when the last picture was taken.</summary>
        public Rigid Pose => _pose;

        public int StickersInView { get; private set; }

        public void SetLayout(StickerLayout layout, double3 pivot)
        {
            Layout = layout;
            Pivot = pivot;
            Reset();
        }

        public void Reset()
        {
            IsTracking = false;
            StickersInView = 0;
            _badRun = _misses = _undecided = 0;
        }

        /// <summary>Where the guitar should be by now. Only looks a short way ahead of the last picture.</summary>
        public Rigid PoseAt(double time) => Moved(math.clamp(time - _lastTime, 0, LongestLead));

        Rigid Moved(double dt)
        {
            double travel = Momentum * (1 - math.exp(-dt / Momentum));
            double3 shift = travel * new double3(_velocity[0], _velocity[1], _velocity[2]);
            double3 turn = travel * new double3(_velocity[3], _velocity[4], _velocity[5]);
            var moved = new Rigid { Rotation = math.mul(Rigid.Turn(turn), _pose.Rotation) };
            moved.Tidy();
            moved.Position = _pose.Apply(Pivot) + shift - math.mul(moved.Rotation, Pivot);
            return moved;
        }

        /// <summary>Takes in one camera image's sightings. Returns true when the pose was updated.</summary>
        public bool Update(double time, CameraView view, NativeArray<StickerSighting> seen)
        {
            _points.Clear();
            StickersInView = 0;
            foreach (StickerSighting s in seen)
            {
                if (!Layout.Stickers.TryGetValue(s.Id, out Rigid on)) continue;
                LayoutLearner.AddCorners(_points, s, on, view);
                StickersInView++;
            }
            Expire(time);
            if (_points.Count == 0)
            {
                _misses++;
                return false;
            }
            if (!IsTracking) return Begin(time, view, seen);

            Predict(math.clamp(time - _lastTime, 0, Patience));
            _lastTime = time;

            for (int attempt = 0; attempt < 4; attempt++)
            {
                AddHeadNoise(_drop);
                if (!Matrix6.Invert(_drop, _prior)) break;
                Rigid pose = _pose;
                if (!PoseSolver.Solve(ref pose, Pivot, _points, PixelNoise, _prior, _information, _work, out double cost, out double pixels, 5)) break;
                if (cost > Surprise * 2 * _points.Count && attempt < 3)
                {
                    // Loosen the grip on the past, and weigh this image again.
                    Scale(_pp, 8);
                    Scale(_vp, 8);
                    Scale(_vv, 8);
                    continue;
                }
                if (pixels > WorstPixels || !Matrix6.Invert(_information, _after)) break;
                Accept(pose);
                _lastSeen = time;
                _badRun = _misses = 0;
                return true;
            }

            // A wrong start, a sticker that moved, or a picture on the wall that looks like a sticker.
            if (++_badRun >= WorstRun) Reset();
            return false;
        }

        void Predict(double dt)
        {
            _pose = Moved(dt);
            double keep = math.exp(-dt / Momentum), travel = Momentum * (1 - keep);
            for (int i = 0; i < 6; i++) _velocity[i] *= keep;

            for (int i = 0; i < 6; i++)
                for (int j = 0; j < 6; j++)
                    _scratch[i, j] = _pp[i, j] + travel * (_vp[i, j] + _vp[j, i]) + travel * travel * _vv[i, j];
            Array.Copy(_scratch, _pp, 36);
            for (int i = 0; i < 6; i++)
                for (int j = 0; j < 6; j++)
                {
                    _vp[i, j] = keep * (_vp[i, j] + travel * _vv[i, j]);
                    _vv[i, j] *= keep * keep;
                }
            for (int i = 0; i < 6; i++)
            {
                double push = i < 3 ? Push * Push : Twist * Twist;
                _pp[i, i] += push * dt * dt * dt / 3;
                _vp[i, i] += push * dt * dt / 2;
                _vv[i, i] += push * dt;
            }
        }

        /// <summary>
        /// The pose covariance as the camera sees it. An error in the headset's own position shifts all
        /// stickers together, so more stickers can't average it away. Only time can.
        /// </summary>
        void AddHeadNoise(double[,] result)
        {
            Array.Copy(_pp, result, 36);
            for (int i = 0; i < 6; i++) result[i, i] += i < 3 ? HeadNoise * HeadNoise : HeadTurnNoise * HeadTurnNoise;
        }

        /// <summary>
        /// Takes on the solved pose, as far as it can be trusted. Pictures only show the pose. What they
        /// imply about the velocity follows from how the two are linked.
        /// </summary>
        void Accept(Rigid solved)
        {
            double3 shift = solved.Apply(Pivot) - _pose.Apply(Pivot);
            double3 turn = Rigid.TurnOf(math.mul(solved.Rotation, math.transpose(_pose.Rotation)));
            Multiply(_pp, _prior, _poseGain);
            Multiply(_vp, _prior, _velocityGain);

            double3 move = 0, twist = 0;
            for (int i = 0; i < 6; i++)
                for (int j = 0; j < 6; j++)
                {
                    double change = j < 3 ? shift[j] : turn[j - 3];
                    if (i < 3) move[i] += _poseGain[i, j] * change;
                    else twist[i - 3] += _poseGain[i, j] * change;
                    _velocity[i] += _velocityGain[i, j] * change;
                }
            var pose = new Rigid { Rotation = math.mul(Rigid.Turn(twist), _pose.Rotation) };
            pose.Tidy();
            pose.Position = _pose.Apply(Pivot) + move - math.mul(pose.Rotation, Pivot);
            _pose = pose;

            // How much uncertainty the picture removed, passed on to the pose, the velocity and their link.
            AddHeadNoise(_drop);
            for (int i = 0; i < 6; i++)
                for (int j = 0; j < 6; j++) _drop[i, j] -= _after[i, j];
            Multiply(_velocityGain, _drop, _scratch);
            SubtractTimesTranspose(_vv, _scratch, _velocityGain);
            SubtractTimesTranspose(_vp, _scratch, _poseGain);
            Multiply(_poseGain, _drop, _scratch);
            SubtractTimesTranspose(_pp, _scratch, _poseGain);
        }

        static void SubtractTimesTranspose(double[,] from, double[,] a, double[,] b)
        {
            for (int i = 0; i < 6; i++)
                for (int j = 0; j < 6; j++)
                    for (int k = 0; k < 6; k++) from[i, j] -= a[i, k] * b[j, k];
        }

        /// <summary>
        /// The parts of a picture where the stickers must be, given what is known. Leaves the list empty,
        /// meaning everywhere, when that isn't known or the last few pictures didn't bear it out.
        /// </summary>
        public void LikelyAreas(double time, CameraView view, List<RectInt> areas)
        {
            const double margin = 36;
            if (!IsTracking || _misses > 2 || _badRun > 0) return;
            Rigid pose = PoseAt(time);
            foreach (Rigid on in Layout.Stickers.Values)
            {
                double2 low = double.MaxValue, high = double.MinValue;
                bool inFront = true;
                for (int i = 0; i < 4 && inFront; i++)
                {
                    inFront = view.TryProject(pose.Apply(on.Apply(StickerLayout.Corner(i))), out double2 p);
                    low = math.min(low, p);
                    high = math.max(high, p);
                }
                if (!inFront || math.any(high < 0) || math.any(low > view.Centre * 2.2)) continue;
                int2 from = (int2)math.floor(low - margin), to = (int2)math.ceil(high + margin);
                areas.Add(new RectInt(from.x, from.y, to.x - from.x, to.y - from.y));
            }
        }

        static void Multiply(double[,] a, double[,] b, double[,] result)
        {
            for (int i = 0; i < 6; i++)
                for (int j = 0; j < 6; j++)
                {
                    double sum = 0;
                    for (int k = 0; k < 6; k++) sum += a[i, k] * b[k, j];
                    result[i, j] = sum;
                }
        }

        static void Scale(double[,] m, double by)
        {
            for (int i = 0; i < 6; i++)
                for (int j = 0; j < 6; j++) m[i, j] *= by;
        }

        bool Begin(double time, CameraView view, NativeArray<StickerSighting> seen)
        {
            Rigid best = default;
            double bestCost = double.MaxValue, otherCost = double.MaxValue;
            foreach (StickerSighting s in seen)
            {
                if (!Layout.Stickers.TryGetValue(s.Id, out Rigid on)) continue;
                if (!StickerLayout.Locate(s, view, _work, out Rigid a, out Rigid b, out _, out double cost)) continue;
                for (int i = 0; i < (cost < double.MaxValue ? 2 : 1); i++)
                {
                    Rigid pose = (i == 0 ? a : b) * on.Inverse();
                    if (!PoseSolver.Solve(ref pose, on.Position, _points, PixelNoise, null, null, _work, out double fit, out _, 15)) continue;
                    bool same = bestCost < double.MaxValue &&
                                math.length(Rigid.TurnOf(math.mul(pose.Rotation, math.transpose(best.Rotation)))) < 0.05;
                    if (fit < bestCost)
                    {
                        if (!same) otherCost = bestCost;
                        best = pose;
                        bestCost = fit;
                    }
                    else if (!same) otherCost = math.min(otherCost, fit);
                }
            }
            if (bestCost > WorstPixels * WorstPixels / (PixelNoise * PixelNoise) * _points.Count) return false;

            // One sticker alone can look the same in two poses. Wait a moment for a clearer view.
            if (otherCost - bestCost < 9 && ++_undecided < 20) return false;
            _undecided = 0;

            if (!PoseSolver.Solve(ref best, Pivot, _points, PixelNoise, null, _information, _work, out _, out _, 3)) return false;
            if (!Matrix6.Invert(_information, _pp)) return false;
            Array.Clear(_vp, 0, 36);
            Array.Clear(_vv, 0, 36);
            for (int i = 0; i < 6; i++)
            {
                _velocity[i] = 0;
                _vv[i, i] = i < 3 ? 0.05 * 0.05 : 0.2 * 0.2;
            }
            _pose = best;
            _lastTime = _lastSeen = time;
            _badRun = 0;
            IsTracking = true;
            return true;
        }

        /// <summary>Call regularly, so that a guitar whose stickers are out of view is eventually reported as lost.</summary>
        public void Expire(double now)
        {
            if (IsTracking && now - _lastSeen > Patience) Reset();
        }
    }
}
