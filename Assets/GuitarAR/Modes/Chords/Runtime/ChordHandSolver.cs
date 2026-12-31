using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace GuitarAR.Modes.Chords
{
    /// <summary>
    /// Works out how a hand holds a chord: fingertips on their notes, a barre lying flat, the thumb behind
    /// the neck, and otherwise as relaxed as possible. Chord charts only say which finger goes where, so
    /// the wrist and the bends are found by least squares (Levenberg-Marquardt).
    /// </summary>
    internal sealed class ChordHandSolver
    {
        /// <summary>Height of a joint's centre above the fretboard when the finger touches it.</summary>
        public const float TouchHeight = 0.0065f;
        const float NeckThickness = 0.022f;
        const int Rounds = 60, N = HandAngles.Count;

        readonly struct Target
        {
            public readonly HandJoint Joint;
            public readonly Vector3 Position;
            public readonly float Weight;
            public Target(HandJoint joint, Vector3 position, float weight) { Joint = joint; Position = position; Weight = weight; }
        }

        readonly GuitarNeckShape _shape;
        readonly List<Target> _targets = new List<Target>();
        readonly bool[] _used = new bool[HandJoints.FingerCount];
        readonly bool[] _flat = new bool[HandJoints.FingerCount];
        readonly HandFrame _frame = new HandFrame(Side.Left);
        readonly HandAngles _angles = new HandAngles();
        readonly float[] _rest = new float[N];
        readonly List<float> _errors = new List<float>();
        float _half;
        bool _barre;

        /// <summary>The pose for a right-handed guitar. Reflect the hand for a left-handed one.</summary>
        public static HandAngles Solve(GuitarNeckShape shape, ChordVoicing voicing) => new ChordHandSolver(shape, voicing).Run();

        /// <summary>
        /// Where each finger presses, for a right-handed guitar. A barre gives its thickest string. Fingers that
        /// share a fret stand in a slanted row, because side by side they would not fit.
        /// </summary>
        public static Vector3 PressPoint(GuitarNeckShape shape, ChordVoicing voicing, Finger finger)
        {
            shape.LeftHanded = false;
            FretNote note = voicing.PressedBy(finger).OrderBy(n => n.String).Last();
            var sharing = voicing.Notes.Where(n => n.Finger != null && n.Fret == note.Fret).Select(n => n.Finger.Value).Distinct().OrderBy(f => f).ToList();
            float place = sharing.Count == 1 ? 0.76f : Mathf.Lerp(sharing.Count == 2 ? 0.5f : 0.3f, 0.82f, sharing.IndexOf(finger) / (sharing.Count - 1f));
            Vector3 p = shape.NotePosition(note.String, note.Fret);
            p.z = Mathf.Lerp(shape.FretDistance(note.Fret - 1), shape.FretDistance(note.Fret), place);
            return p;
        }

        ChordHandSolver(GuitarNeckShape shape, ChordVoicing voicing)
        {
            _shape = shape;
            _shape.LeftHanded = false;
            Vector3 middle = Vector3.zero;
            int count = 0;
            for (var f = Finger.Index; f <= Finger.Little; f++)
            {
                var pressed = voicing.PressedBy(f).OrderBy(n => n.String).ToList();
                if (pressed.Count == 0) continue;
                _used[(int)f] = true;
                Vector3 tip = PressPoint(shape, voicing, f) + Vector3.up * TouchHeight;
                HandJoint tipJoint = HandJoints.Tip(f);
                if (pressed.Count > 1)
                {
                    // A barre reaches a little past its thickest string and lies along the fret.
                    _flat[(int)f] = true;
                    if (f == Finger.Index && pressed[pressed.Count - 1].String >= 5) _barre = true;
                    tip.x += 0.003f;
                    float across = Mathf.Abs(tip.x - _shape.NotePosition(pressed[0].String, pressed[0].Fret).x);
                    _targets.Add(new Target(tipJoint - 1, tip + Vector3.left * 0.022f, 0.6f));
                    if (across > 0.022f) _targets.Add(new Target(tipJoint - 2, tip + new Vector3(-0.048f, 0.001f, 0f), 0.6f));
                }
                _targets.Add(new Target(tipJoint, tip, 1f));
                middle += tip - Vector3.forward * (((int)f - 2.5f) * 0.018f);
                count++;
            }
            middle /= count;
            _half = Mathf.Lerp(shape.StringSpreadAtNut, shape.StringSpreadAtBridge, middle.z / shape.ScaleLength) * 0.5f + 0.003f;

            // The thumb is nearer the headstock than the fingers. For open shapes its tip rests on the upper edge
            // of the neck. A full barre needs its strength, so there it presses the middle of the back.
            Vector3 thumb = _barre ? new Vector3(-0.002f, -NeckThickness - 0.008f, 0f) : new Vector3(_half + 0.003f, -0.013f, 0f);
            _targets.Add(new Target(HandJoint.ThumbTip, thumb + Vector3.forward * (middle.z - 0.033f), 0.3f));

            float[] r = _rest;
            // Seen in lesson videos: the knuckles stay beside the neck, level with the fretboard, and the index
            // finger's side of the hand is closest to it. A barre turns the hand square to the neck and lower.
            r[HandAngles.Wrist] = _barre ? -5.8f : -4.8f;
            r[HandAngles.Wrist + 1] = _barre ? -7.5f : -8.5f;
            r[HandAngles.Wrist + 2] = middle.z * 100f;
            r[HandAngles.Turn + 1] = _barre ? 0f : -0.35f;
            r[HandAngles.Turn + 2] = _barre ? -0.2f : -0.1f;
            r[HandAngles.Thumb] = 0.5f;
            r[HandAngles.Thumb + 1] = 0.1f;
            r[HandAngles.Thumb + 2] = 0.2f;
            r[HandAngles.Thumb + 3] = 0.2f;
            for (var f = Finger.Index; f <= Finger.Little; f++)
            {
                r[HandAngles.IndexOf(f, HandAngles.Bend)] = _flat[(int)f] ? 1.0f : 0.5f;
                r[HandAngles.IndexOf(f, HandAngles.Curl)] = _flat[(int)f] ? 0.2f : 1.5f;
                r[HandAngles.IndexOf(f, HandAngles.Spread)] = (2.5f - (int)f) * 0.08f;
            }
            Array.Copy(r, _angles.Values, N);
        }

        HandAngles Run()
        {
            float[] x = _angles.Values;
            float[] e = Errors();
            int m = e.Length;
            var jacobian = new float[m, N];
            var a = new double[N, N + 1];
            var normal = new double[N, N + 1];
            var step = new double[N];
            var before = new float[N];
            double cost = Cost(e), damping = 1e-2;

            for (int round = 0; round < Rounds; round++)
            {
                const float h = 2e-3f;
                for (int j = 0; j < N; j++)
                {
                    float keep = x[j];
                    x[j] = keep + h;
                    float[] moved = Errors();
                    x[j] = keep;
                    for (int i = 0; i < m; i++) jacobian[i, j] = (moved[i] - e[i]) / h;
                }

                Array.Copy(x, before, N);
                for (int r = 0; r < N; r++)
                    for (int c = 0; c <= N; c++)
                    {
                        double sum = 0;
                        for (int i = 0; i < m; i++) sum += (double)jacobian[i, r] * (c == N ? -e[i] : jacobian[i, c]);
                        normal[r, c] = sum;
                    }
                bool better = false;
                double gain = 0;
                for (int attempt = 0; attempt < 8 && !better; attempt++)
                {
                    Array.Copy(normal, a, a.Length);
                    for (int i = 0; i < N; i++) a[i, i] = a[i, i] * (1 + damping) + 1e-6;
                    Eliminate(a, step);
                    for (int j = 0; j < N; j++) x[j] = before[j] + Mathf.Clamp((float)step[j], -0.5f, 0.5f);
                    float[] next = Errors();
                    double nextCost = Cost(next);
                    better = nextCost < cost;
                    if (better)
                    {
                        gain = cost - nextCost;
                        cost = nextCost;
                        e = next;
                        damping = Math.Max(damping * 0.3, 1e-7);
                    }
                    else
                    {
                        Array.Copy(before, x, N);
                        damping *= 5;
                    }
                }
                if (!better || gain < cost * 1e-5) break;
            }
            return _angles;
        }

        /// <summary>
        /// What is wrong with the current pose, in units where 1 is clearly noticeable: a fingertip
        /// 1 mm off its note, or a joint 20 to 30 degrees away from relaxed.
        /// </summary>
        float[] Errors()
        {
            _errors.Clear();
            _angles.Pose(_frame);
            foreach (Target t in _targets)
            {
                Vector3 off = (_frame[t.Joint].position - t.Position) * (1000f * t.Weight);
                _errors.Add(off.x);
                _errors.Add(off.y);
                _errors.Add(off.z);
            }

            float[] v = _angles.Values;
            for (int i = 0; i < 3; i++) _errors.Add((v[HandAngles.Wrist + i] - _rest[HandAngles.Wrist + i]) * 0.35f);
            for (int i = HandAngles.Turn; i < HandAngles.Thumb; i++) _errors.Add((v[i] - _rest[i]) * 1.6f);
            for (int i = HandAngles.Thumb; i < HandAngles.Fingers; i++) _errors.Add((v[i] - _rest[i]) * 1.2f);
            Limit(v[HandAngles.Thumb + 2], -0.2f, 1.0f);
            Limit(v[HandAngles.Thumb + 3], -0.3f, 1.2f);

            for (var f = Finger.Index; f <= Finger.Little; f++)
            {
                float bend = v[HandAngles.IndexOf(f, HandAngles.Bend)], curl = v[HandAngles.IndexOf(f, HandAngles.Curl)], spread = v[HandAngles.IndexOf(f, HandAngles.Spread)];
                _errors.Add((bend - _rest[HandAngles.IndexOf(f, HandAngles.Bend)]) * 0.8f);
                _errors.Add((curl - _rest[HandAngles.IndexOf(f, HandAngles.Curl)]) * 0.8f);
                _errors.Add((spread - _rest[HandAngles.IndexOf(f, HandAngles.Spread)]) * 2.5f);
                Limit(bend, -0.3f, 1.6f);
                Limit(curl, 0f, 1.8f);
                Limit(spread, -0.45f, 0.45f);

                int tip = (int)HandJoints.Tip(f);
                // Nothing may sink into the neck, and a finger that is not a barre must clear the other strings.
                Clear(tip - 1, _flat[(int)f] ? 0.006f : 0.014f);
                Clear(tip - 2, _flat[(int)f] ? 0.007f : 0.018f);
    
                Vector3 p = _frame.Joints[tip].position;
                _errors.Add(_used[(int)f] ? 0f : (p.y - 0.022f) * 150f);
                _errors.Add(_used[(int)f] ? 0f : Mathf.Max(0f, 0.016f - p.y) * 800f);
                if (f < Finger.Little)
                {
                    // Neighbours stay in order along the neck.
                    float apart = _frame.Joints[tip + 4].position.z - _frame.Joints[tip - 1].position.z;
                    _errors.Add(Mathf.Max(0f, 0.012f - apart) * 200f);
                }
            }
            for (var j = HandJoint.ThumbProximal; j < HandJoint.ThumbTip; j++)
            {
                Vector3 from = _frame[j].position, to = _frame[j + 1].position;
                OutsideNeck((from + to) * 0.5f);
                OutsideNeck(to);
            }
            return _errors.ToArray();
        }

        void Limit(float value, float least, float most) =>
            _errors.Add((Mathf.Max(0f, value - most) + Mathf.Max(0f, least - value)) * 20f);

        void Clear(int joint, float height)
        {
            Vector3 p = _frame.Joints[joint].position;
            // Fades in over the edge of the fretboard, so that the fingers can come around it.
            float over = Mathf.Clamp01((p.x + _half + 0.008f) / 0.008f);
            _errors.Add(Mathf.Max(0f, height - p.y) * over * 400f);
        }

        /// <summary>The thumb goes around the neck, whose back is about half an ellipse.</summary>
        void OutsideNeck(Vector3 p)
        {
            const float thumbRadius = 0.008f;
            float across = p.x / (_half + thumbRadius), deep = p.y / (NeckThickness + thumbRadius);
            _errors.Add(Mathf.Max(0f, 1f - Mathf.Sqrt(across * across + deep * deep)) * 30f);
        }

        static double Cost(float[] errors)
        {
            double sum = 0;
            foreach (float e in errors) sum += (double)e * e;
            return sum;
        }

        static void Eliminate(double[,] a, double[] x)
        {
            for (int c = 0; c < N; c++)
            {
                int best = c;
                for (int r = c + 1; r < N; r++) if (Math.Abs(a[r, c]) > Math.Abs(a[best, c])) best = r;
                if (best != c) for (int k = c; k <= N; k++) (a[c, k], a[best, k]) = (a[best, k], a[c, k]);
                for (int r = c + 1; r < N; r++)
                {
                    double by = a[r, c] / a[c, c];
                    for (int k = c; k <= N; k++) a[r, k] -= by * a[c, k];
                }
            }
            for (int r = N - 1; r >= 0; r--)
            {
                double sum = a[r, N];
                for (int k = r + 1; k < N; k++) sum -= a[r, k] * x[k];
                x[r] = sum / a[r, r];
            }
        }
    }
}
