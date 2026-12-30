using UnityEngine;

namespace GuitarAR.Modes.Chords
{
    /// <summary>
    /// A left hand of average size described by a few angles, and the joints that follow from them.
    /// Neck space is used throughout: see <see cref="GuitarNeckShape"/> for its axes. Between two poses
    /// the angles can be blended, so fingers bend instead of shrinking on the way.
    /// </summary>
    internal sealed class HandAngles
    {
        // Wrist position in centimetres, then wrist rotation, then the thumb, then four fingers. In radians,
        // so that one unit of anything is a movement of roughly the same size.
        public const int Wrist = 0, Turn = 3, Thumb = 6, Fingers = 10, PerFinger = 3, Count = Fingers + 4 * PerFinger;
        public const int Bend = 0, Curl = 1, Spread = 2;

        public readonly float[] Values = new float[Count];

        public static int IndexOf(Finger finger, int part) => Fingers + ((int)finger - 1) * PerFinger + part;

        public void Blend(HandAngles from, HandAngles to, float t)
        {
            for (int i = 0; i < Count; i++) Values[i] = Mathf.Lerp(from.Values[i], to.Values[i], t);
        }

        // Metres from the wrist with the palm down and the fingers along +Z. For a left hand the thumb is on the +X side.
        static readonly Vector3[] Knuckles =
        {
            new Vector3(0.022f, -0.012f, 0.028f), new Vector3(0.026f, 0.002f, 0.092f),
            new Vector3(0.004f, 0.004f, 0.094f), new Vector3(-0.016f, 0.001f, 0.088f), new Vector3(-0.034f, -0.006f, 0.078f)
        };

        static readonly float[][] Bones =
        {
            new[] { 0.042f, 0.034f, 0.026f }, new[] { 0.042f, 0.026f, 0.022f }, new[] { 0.047f, 0.030f, 0.023f },
            new[] { 0.043f, 0.028f, 0.023f }, new[] { 0.036f, 0.023f, 0.021f }
        };

        /// <summary>
        /// Fingers leave the hand along +Y, away from the fretboard, and bend towards +X, over the strings.
        /// The index finger is then nearest the headstock.
        /// </summary>
        static readonly Quaternion Natural = Quaternion.LookRotation(Vector3.up, Vector3.left);

        /// <summary>Fills in all joints of <paramref name="frame"/>, in metres.</summary>
        public void Pose(HandFrame frame)
        {
            float[] v = Values;
            var wrist = new Vector3(v[Wrist], v[Wrist + 1], v[Wrist + 2]) * 0.01f;
            var turn = new Vector3(v[Turn], v[Turn + 1], v[Turn + 2]);
            Quaternion rotation = Quaternion.AngleAxis(turn.magnitude * Mathf.Rad2Deg, turn) * Natural;
            Pose At(Vector3 local, Quaternion r) => new Pose(wrist + rotation * local, rotation * r);

            frame.Joints[(int)HandJoint.Wrist] = At(Vector3.zero, Quaternion.identity);
            frame.Joints[(int)HandJoint.Palm] = At(new Vector3(0f, 0f, 0.055f), Quaternion.identity);

            for (int f = 0; f < HandJoints.FingerCount; f++)
            {
                bool thumb = f == 0;
                int joint = thumb ? 2 : 6 + (f - 1) * 5;
                Vector3 p = Knuckles[f];
                Quaternion r;
                float middle, end;
                if (thumb)
                {
                    r = Quaternion.Euler(v[Thumb] * Mathf.Rad2Deg, v[Thumb + 1] * Mathf.Rad2Deg, 0f);
                    middle = v[Thumb + 2];
                    end = v[Thumb + 3];
                }
                else
                {
                    int i = IndexOf((Finger)f, 0);
                    frame.Joints[joint++] = At(new Vector3(p.x * 0.6f, p.y * 0.5f, 0.022f), Quaternion.identity);
                    r = Quaternion.Euler(0f, v[i + Spread] * Mathf.Rad2Deg, 0f) * Quaternion.Euler(v[i + Bend] * Mathf.Rad2Deg, 0f, 0f);
                    middle = v[i + Curl];
                    // The last joint can't be bent on its own. It follows the middle one.
                    end = middle * 0.6f;
                }
                for (int b = 0; b < 3; b++)
                {
                    if (b > 0) r *= Quaternion.Euler((b == 1 ? middle : end) * Mathf.Rad2Deg, 0f, 0f);
                    frame.Joints[joint++] = At(p, r);
                    p += r * Vector3.forward * Bones[f][b];
                }
                frame.Joints[joint] = At(p, r);
            }
        }

        /// <summary>Turns the left hand of a right-handed player into the right hand of a left-handed one.</summary>
        public static void Reflect(HandFrame frame)
        {
            frame.Side = frame.Side == Side.Left ? Side.Right : Side.Left;
            for (int i = 0; i < HandJoints.Count; i++)
            {
                Pose p = frame.Joints[i];
                frame.Joints[i] = new Pose(new Vector3(-p.position.x, p.position.y, p.position.z),
                    new Quaternion(p.rotation.x, -p.rotation.y, -p.rotation.z, p.rotation.w));
            }
        }
    }
}
