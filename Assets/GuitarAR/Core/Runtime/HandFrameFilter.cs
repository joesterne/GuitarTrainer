using UnityEngine;

namespace GuitarAR
{
    /// <summary>
    /// Steadies a hand without making it lag. Enlarging a hand enlarges its jitter too, so this
    /// matters more here than for life-size hands.
    ///
    /// This is a One Euro filter: heavy smoothing while still, light smoothing while moving fast.
    /// Fingers are filtered relative to the wrist, so moving along the neck doesn't blur them, and
    /// fingers that the headset is unsure of (usually hidden by the neck) are smoothed harder.
    /// </summary>
    public sealed class HandFrameFilter
    {
        [System.Serializable]
        public struct Settings
        {
            [Tooltip("Smoothing while still, in Hz. Lower is steadier and laggier.")]
            public float MinCutoff;
            [Tooltip("How quickly smoothing eases off with speed, in Hz per metre per second.")]
            public float SpeedCoefficient;
            [Tooltip("Multiplies the cutoff for fingers that the headset reports with low confidence.")]
            [Range(0.05f, 1f)] public float LowConfidenceFactor;

            public static Settings Default => new Settings
            {
                MinCutoff = 3f, SpeedCoefficient = 60f, LowConfidenceFactor = 0.3f
            };
        }

        const float SpeedCutoff = 5f;
        const float MaxGap = 0.25f;

        public Settings Tuning = Settings.Default;

        readonly Vector3[] _position = new Vector3[HandJoints.Count];
        readonly Vector3[] _rawPosition = new Vector3[HandJoints.Count];
        readonly Vector3[] _velocity = new Vector3[HandJoints.Count];
        readonly Quaternion[] _rotation = new Quaternion[HandJoints.Count];
        double _lastTime;
        bool _hasState;

        public void Reset() => _hasState = false;

        /// <summary>Filters <paramref name="raw"/> into <paramref name="result"/>, which may be the same object.</summary>
        public void Apply(HandFrame raw, HandFrame result)
        {
            if (!raw.IsTracked)
            {
                // Keep the last good pose so that the view can fade it out in place.
                if (_hasState) WriteTo(result);
                CopyStatus(raw, result);
                return;
            }

            Pose wrist = raw[HandJoint.Wrist];
            Quaternion toWrist = Quaternion.Inverse(wrist.rotation);
            float dt = (float)(raw.Time - _lastTime);
            bool restart = !_hasState || dt > MaxGap || dt < 0f;

            if (!restart && dt <= 0f)
            {
                WriteTo(result);
                CopyStatus(raw, result);
                return;
            }

            for (int i = 0; i < HandJoints.Count; i++)
            {
                bool isWrist = i == (int)HandJoint.Wrist;
                Vector3 p = isWrist ? wrist.position : toWrist * (raw.Joints[i].position - wrist.position);
                Quaternion r = isWrist ? wrist.rotation : toWrist * raw.Joints[i].rotation;

                if (restart)
                {
                    _position[i] = p;
                    _velocity[i] = Vector3.zero;
                    _rotation[i] = r;
                }
                else
                {
                    Vector3 velocity = (p - _rawPosition[i]) / dt;
                    _velocity[i] = Vector3.Lerp(_velocity[i], velocity, Alpha(SpeedCutoff, dt));
                    float cutoff = Tuning.MinCutoff + Tuning.SpeedCoefficient * _velocity[i].magnitude;
                    Finger? finger = HandJoints.FingerOf(i);
                    bool sure = finger.HasValue ? raw.FingerHighConfidence[(int)finger.Value] : raw.IsHighConfidence;
                    if (!sure) cutoff *= Tuning.LowConfidenceFactor;
                    float a = Alpha(cutoff, dt);
                    _position[i] = Vector3.Lerp(_position[i], p, a);
                    _rotation[i] = Quaternion.Slerp(_rotation[i], r, a);
                }
                _rawPosition[i] = p;
            }

            _lastTime = raw.Time;
            _hasState = true;
            WriteTo(result);
            CopyStatus(raw, result);
        }

        void WriteTo(HandFrame result)
        {
            int w = (int)HandJoint.Wrist;
            for (int i = 0; i < HandJoints.Count; i++)
            {
                result.Joints[i] = i == w
                    ? new Pose(_position[w], _rotation[w])
                    : new Pose(_position[w] + _rotation[w] * _position[i], _rotation[w] * _rotation[i]);
            }
        }

        static void CopyStatus(HandFrame raw, HandFrame result)
        {
            if (ReferenceEquals(raw, result)) return;
            result.Side = raw.Side;
            result.Time = raw.Time;
            result.IsTracked = raw.IsTracked;
            result.IsHighConfidence = raw.IsHighConfidence;
            System.Array.Copy(raw.FingerHighConfidence, result.FingerHighConfidence, HandJoints.FingerCount);
        }

        static float Alpha(float cutoff, float dt)
        {
            float tau = 1f / (2f * Mathf.PI * cutoff);
            return 1f / (1f + tau / dt);
        }
    }
}
