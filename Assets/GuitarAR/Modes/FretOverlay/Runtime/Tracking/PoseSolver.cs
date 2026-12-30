using System.Collections.Generic;
using Unity.Mathematics;
using UnityEngine;

namespace GuitarAR.Modes.FretOverlay
{
    /// <summary>A position and rotation in double precision.</summary>
    public struct Rigid
    {
        public double3x3 Rotation;
        public double3 Position;

        public static Rigid Identity => new Rigid { Rotation = double3x3.identity };

        public Rigid(double3x3 rotation, double3 position)
        {
            Rotation = rotation;
            Position = position;
        }

        public Rigid(Pose pose) : this(new double3x3(new float3x3((quaternion)pose.rotation)), (float3)pose.position) { }

        public Pose ToPose() => new Pose((float3)Position, math.normalize(new quaternion((float3x3)Rotation)));

        public double3 Apply(double3 p) => math.mul(Rotation, p) + Position;

        public Rigid Inverse()
        {
            double3x3 back = math.transpose(Rotation);
            return new Rigid(back, -math.mul(back, Position));
        }

        public static Rigid operator *(Rigid a, Rigid b) =>
            new Rigid(math.mul(a.Rotation, b.Rotation), a.Apply(b.Position));

        /// <summary>Rotation by a vector whose length is the angle in radians.</summary>
        public static double3x3 Turn(double3 w)
        {
            double angle = math.length(w);
            if (angle < 1e-12) return double3x3.identity;
            double3 a = w / angle;
            double s = math.sin(angle), c = math.cos(angle), k = 1 - c;
            return new double3x3(
                c + a.x * a.x * k, a.x * a.y * k - a.z * s, a.x * a.z * k + a.y * s,
                a.y * a.x * k + a.z * s, c + a.y * a.y * k, a.y * a.z * k - a.x * s,
                a.z * a.x * k - a.y * s, a.z * a.y * k + a.x * s, c + a.z * a.z * k);
        }

        /// <summary>The rotation vector of a rotation matrix. The reverse of <see cref="Turn"/>.</summary>
        public static double3 TurnOf(double3x3 r)
        {
            double3 v = new double3(r.c1.z - r.c2.y, r.c2.x - r.c0.z, r.c0.y - r.c1.x) * 0.5;
            double s = math.length(v), c = (r.c0.x + r.c1.y + r.c2.z - 1) * 0.5;
            if (s < 1e-9) return v;
            return v * (math.atan2(s, c) / s);
        }

        /// <summary>Removes the rounding error that builds up when rotations are multiplied many times.</summary>
        public void Tidy()
        {
            double3 x = math.normalize(Rotation.c0);
            double3 y = math.normalize(Rotation.c1 - x * math.dot(x, Rotation.c1));
            Rotation = new double3x3(x, y, math.cross(x, y));
        }
    }

    /// <summary>One camera image's geometry. Pixels are counted from the bottom left, with y up.</summary>
    public struct CameraView
    {
        public Rigid Pose;
        public double2 Focal, Centre;

        public bool TryProject(double3 world, out double2 pixel)
        {
            double3 p = math.mul(math.transpose(Pose.Rotation), world - Pose.Position);
            pixel = p.z > 0.01 ? Focal * p.xy / p.z + Centre : default;
            return p.z > 0.01;
        }

        /// <summary>The same view, as seen by something that sits at <paramref name="frame"/> in the world.</summary>
        public CameraView In(Rigid frame) =>
            new CameraView { Pose = frame.Inverse() * Pose, Focal = Focal, Centre = Centre };
    }

    /// <summary>A known point on an object, and the pixel where a camera saw it.</summary>
    public struct Observation
    {
        public double3 Point;
        public double2 Pixel;
        public CameraView View;
    }

    /// <summary>
    /// Finds where an object is from points seen by cameras, optionally combined with an earlier
    /// estimate. Movements have six numbers: metres of the pivot, then radians about it.
    /// </summary>
    public static class PoseSolver
    {
        public sealed class Workspace
        {
            internal readonly double[,] Normal = new double[6, 6], Factor = new double[6, 6];
            internal readonly double[] Side = new double[6], Step = new double[6];
        }

        /// <param name="priorInformation">Inverse covariance of the starting pose, or null to trust only the cameras.</param>
        /// <param name="information">Receives the inverse covariance of the answer. Pass null if it isn't needed.</param>
        /// <param name="cost">Sum of squared errors, in units of the expected error, including the prior's share.</param>
        /// <param name="pixelError">Root mean square distance between the seen and expected points, in pixels.</param>
        public static bool Solve(ref Rigid pose, double3 pivot, List<Observation> seen, double sigmaPixels,
            double[,] priorInformation, double[,] information, Workspace work, out double cost, out double pixelError,
            int iterations = 8)
        {
            Rigid start = pose;
            double weight = 1 / (sigmaPixels * sigmaPixels);
            cost = pixelError = double.MaxValue;
            for (int iteration = 0; ; iteration++)
            {
                System.Array.Clear(work.Normal, 0, 36);
                System.Array.Clear(work.Side, 0, 6);
                double3 pivotNow = pose.Apply(pivot);
                double squares = 0;
                foreach (Observation o in seen)
                {
                    double3 arm = math.mul(pose.Rotation, o.Point - pivot);
                    double3x3 toCamera = math.transpose(o.View.Pose.Rotation);
                    double3 p = math.mul(toCamera, pivotNow + arm - o.View.Pose.Position);
                    if (p.z < 0.02) return false;
                    double2 error = o.Pixel - (o.View.Focal * p.xy / p.z + o.View.Centre);
                    squares += math.lengthsq(error);
                    // How the pixel moves with the world position of the point.
                    double3 du = o.View.Focal.x / p.z * (toCamera.Row(0) - p.x / p.z * toCamera.Row(2));
                    double3 dv = o.View.Focal.y / p.z * (toCamera.Row(1) - p.y / p.z * toCamera.Row(2));
                    Add(work, du, math.cross(arm, du), error.x, weight);
                    Add(work, dv, math.cross(arm, dv), error.y, weight);
                }
                cost = squares * weight;
                pixelError = math.sqrt(squares / math.max(1, seen.Count));

                if (priorInformation != null)
                {
                    double3 moved = pivotNow - start.Apply(pivot);
                    double3 turned = Rigid.TurnOf(math.mul(pose.Rotation, math.transpose(start.Rotation)));
                    for (int i = 0; i < 6; i++)
                    {
                        double pull = 0;
                        for (int j = 0; j < 6; j++)
                        {
                            double d = j < 3 ? moved[j] : turned[j - 3];
                            pull += priorInformation[i, j] * d;
                            work.Normal[i, j] += priorInformation[i, j];
                        }
                        work.Side[i] -= pull;
                        cost += pull * (i < 3 ? moved[i] : turned[i - 3]);
                    }
                }

                if (iteration == iterations)
                {
                    if (information != null) System.Array.Copy(work.Normal, information, 36);
                    return !double.IsNaN(cost);
                }
                if (!Matrix6.Solve(work.Normal, work.Side, work.Step, work.Factor)) return false;
                double3 shift = new double3(work.Step[0], work.Step[1], work.Step[2]);
                double3 turn = new double3(work.Step[3], work.Step[4], work.Step[5]);
                double angle = math.length(turn);
                if (angle > 0.5) turn *= 0.5 / angle;
                pose.Rotation = math.mul(Rigid.Turn(turn), pose.Rotation);
                pose.Tidy();
                pose.Position = pivotNow + shift - math.mul(pose.Rotation, pivot);
                if (math.length(shift) < 1e-7 && angle < 1e-7) iteration = iterations - 1;
            }
        }

        static void Add(Workspace work, double3 move, double3 turn, double error, double weight)
        {
            for (int i = 0; i < 6; i++)
            {
                double a = (i < 3 ? move[i] : turn[i - 3]) * weight;
                work.Side[i] += a * error;
                for (int j = 0; j < 6; j++) work.Normal[i, j] += a * (j < 3 ? move[j] : turn[j - 3]);
            }
        }

        static double3 Row(this double3x3 m, int i) => new double3(m.c0[i], m.c1[i], m.c2[i]);
    }

    /// <summary>The little linear algebra that the tracker needs, for symmetric 6 by 6 matrices.</summary>
    public static class Matrix6
    {
        public static bool Factorise(double[,] a, double[,] lower)
        {
            for (int i = 0; i < 6; i++)
                for (int j = 0; j <= i; j++)
                {
                    double sum = a[i, j];
                    for (int k = 0; k < j; k++) sum -= lower[i, k] * lower[j, k];
                    if (i != j) lower[i, j] = sum / lower[j, j];
                    else if (sum <= 1e-12 || double.IsNaN(sum)) return false;
                    else lower[i, i] = math.sqrt(sum);
                }
            return true;
        }

        public static bool Solve(double[,] a, double[] b, double[] x, double[,] lower)
        {
            if (!Factorise(a, lower)) return false;
            Substitute(lower, b, x);
            return true;
        }

        static void Substitute(double[,] lower, double[] b, double[] x)
        {
            for (int i = 0; i < 6; i++)
            {
                double sum = b[i];
                for (int k = 0; k < i; k++) sum -= lower[i, k] * x[k];
                x[i] = sum / lower[i, i];
            }
            for (int i = 5; i >= 0; i--)
            {
                double sum = x[i];
                for (int k = i + 1; k < 6; k++) sum -= lower[k, i] * x[k];
                x[i] = sum / lower[i, i];
            }
        }

        public static bool Invert(double[,] a, double[,] result)
        {
            var lower = new double[6, 6];
            if (!Factorise(a, lower)) return false;
            var unit = new double[6];
            var column = new double[6];
            for (int c = 0; c < 6; c++)
            {
                System.Array.Clear(unit, 0, 6);
                unit[c] = 1;
                Substitute(lower, unit, column);
                for (int r = 0; r < 6; r++) result[r, c] = column[r];
            }
            return true;
        }
    }
}
