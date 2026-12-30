using UnityEngine;

namespace GuitarAR
{
    /// <summary>
    /// A made-up player for the editor and tests: the left hand changes chords on a neck and the
    /// right hand strums. It exercises the drawing code, and says nothing about real tracking.
    /// </summary>
    public sealed class DemoHands : IHandPoseSource
    {
        // Rest pose of a right hand, palm down, fingers along +Z, in metres from the wrist.
        static readonly Vector3[] KnuckleOffsets =
        {
            new Vector3(-0.022f, -0.012f, 0.028f), new Vector3(-0.026f, 0.002f, 0.092f),
            new Vector3(-0.004f, 0.004f, 0.094f), new Vector3(0.016f, 0.001f, 0.088f), new Vector3(0.034f, -0.006f, 0.078f)
        };

        static readonly float[][] BoneLengths =
        {
            new[] { 0.042f, 0.034f, 0.026f }, new[] { 0.042f, 0.026f, 0.022f }, new[] { 0.047f, 0.030f, 0.023f },
            new[] { 0.043f, 0.028f, 0.023f }, new[] { 0.034f, 0.021f, 0.020f }
        };

        readonly Transform _origin;
        readonly System.Func<double> _clock;

        /// <param name="origin">The floor below the player, facing the way they face. Null means the world origin.</param>
        public DemoHands(Transform origin = null, System.Func<double> clock = null)
        {
            _origin = origin;
            _clock = clock;
        }

        public bool IsAvailable => true;

        public void Read(HandFrame into)
        {
            float t = (float)(_clock != null ? _clock() : into.Time);
            bool left = into.Side == Side.Left;
            Vector3 position;
            Quaternion rotation;
            if (left)
            {
                position = new Vector3(-0.42f + 0.05f * Mathf.Sin(t * 0.5f), 1.06f, 0.30f);
                rotation = Quaternion.LookRotation(new Vector3(0.35f, 0.75f, 0.35f), new Vector3(-0.2f, -0.3f, 1f));
            }
            else
            {
                float strum = Mathf.Sin(t * 6f);
                position = new Vector3(0.24f, 0.98f + 0.04f * strum, 0.30f);
                rotation = Quaternion.LookRotation(new Vector3(-0.9f, -0.25f + 0.25f * strum, 0.15f), new Vector3(0f, 0.25f, 1f));
            }

            Build(into, position, rotation, f => Curl(left, f, t));
            into.IsTracked = true;
            into.IsHighConfidence = true;
            for (int f = 0; f < HandJoints.FingerCount; f++) into.FingerHighConfidence[f] = true;

            if (_origin == null) return;
            for (int i = 0; i < HandJoints.Count; i++)
                into.Joints[i] = new Pose(_origin.TransformPoint(into.Joints[i].position), _origin.rotation * into.Joints[i].rotation);
        }

        static float Curl(bool left, int finger, float t)
        {
            if (!left) return finger == 0 ? 15f : 38f;
            float change = 0.5f + 0.5f * Mathf.Sin(t * 1.3f + finger * 1.7f);
            return finger == 0 ? 12f : Mathf.Lerp(30f, 58f, change);
        }

        static void Build(HandFrame frame, Vector3 wrist, Quaternion rotation, System.Func<int, float> curlDegrees)
        {
            float mirror = frame.Side == Side.Left ? -1f : 1f;
            Vector3 Flip(Vector3 v) => new Vector3(v.x * mirror, v.y, v.z);
            Pose At(Vector3 local, Quaternion r) => new Pose(wrist + rotation * local, rotation * r);

            frame.Joints[(int)HandJoint.Wrist] = At(Vector3.zero, Quaternion.identity);
            frame.Joints[(int)HandJoint.Palm] = At(new Vector3(0f, 0f, 0.055f), Quaternion.identity);

            for (int f = 0; f < HandJoints.FingerCount; f++)
            {
                bool thumb = f == 0;
                int joint = thumb ? 2 : 6 + (f - 1) * 5;
                Vector3 p = Flip(KnuckleOffsets[f]);
                float curl = curlDegrees(f);
                Quaternion r = thumb ? Quaternion.Euler(10f, -38f * mirror, 0f) : Quaternion.Euler(0f, (f - 2) * 3f * mirror, 0f);
                if (!thumb) frame.Joints[joint++] = At(new Vector3(p.x * 0.6f, p.y * 0.5f, 0.022f), Quaternion.identity);

                for (int b = 0; b < 3; b++)
                {
                    if (!thumb || b > 0) r *= Quaternion.Euler(curl, 0f, 0f);
                    frame.Joints[joint++] = At(p, r);
                    p += r * Vector3.forward * BoneLengths[f][b];
                }
                frame.Joints[joint] = At(p, r);
            }
        }
    }
}
