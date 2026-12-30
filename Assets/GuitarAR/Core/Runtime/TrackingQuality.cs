using System.Globalization;
using System.Text;
using UnityEngine;

namespace GuitarAR
{
    /// <summary>Measures how well the headset saw one hand over a period of time, from raw frames.</summary>
    public sealed class TrackingQuality
    {
        public int Frames { get; private set; }
        public int TrackedFrames { get; private set; }
        public int HighConfidenceFrames { get; private set; }
        public int Dropouts { get; private set; }
        public float LongestDropout { get; private set; }

        readonly int[] _fingerHigh = new int[HandJoints.FingerCount];
        readonly Vector3[] _tip1 = new Vector3[HandJoints.FingerCount];
        readonly Vector3[] _tip2 = new Vector3[HandJoints.FingerCount];
        int _history;
        double _jitterSum;
        int _jitterCount;
        bool _wasTracked;
        double _lostAt;

        public float TrackedShare => Share(TrackedFrames);
        public float HighConfidenceShare => Share(HighConfidenceFrames);
        public float FingerShare(Finger f) => Share(_fingerHigh[(int)f]);

        /// <summary>
        /// RMS frame-to-frame shake of the fingertips relative to the wrist, in millimetres.
        /// Uses the second difference, so steady movement does not count as shake.
        /// </summary>
        public float JitterMillimetres =>
            _jitterCount == 0 ? 0f : (float)System.Math.Sqrt(_jitterSum / _jitterCount) * 1000f;

        public void Add(HandFrame raw)
        {
            Frames++;
            if (!raw.IsTracked)
            {
                if (_wasTracked)
                {
                    Dropouts++;
                    _lostAt = raw.Time;
                }
                if (Dropouts > 0) LongestDropout = Mathf.Max(LongestDropout, (float)(raw.Time - _lostAt));
                _wasTracked = false;
                _history = 0;
                return;
            }

            if (!_wasTracked && Dropouts > 0)
                LongestDropout = Mathf.Max(LongestDropout, (float)(raw.Time - _lostAt));
            _wasTracked = true;
            TrackedFrames++;
            if (raw.IsHighConfidence) HighConfidenceFrames++;

            Pose wrist = raw[HandJoint.Wrist];
            Quaternion toWrist = Quaternion.Inverse(wrist.rotation);
            for (int f = 0; f < HandJoints.FingerCount; f++)
            {
                if (raw.FingerHighConfidence[f]) _fingerHigh[f]++;
                Vector3 tip = toWrist * (raw.Tip((Finger)f).position - wrist.position);
                if (_history >= 2)
                {
                    // White noise of variance s² has a second difference of variance 6s².
                    _jitterSum += (tip - 2f * _tip1[f] + _tip2[f]).sqrMagnitude / 6f;
                    _jitterCount++;
                }
                _tip2[f] = _tip1[f];
                _tip1[f] = tip;
            }
            _history++;
        }

        float Share(int n) => Frames == 0 ? 0f : (float)n / Frames;

        public const string CsvHeader =
            "tracked,high_confidence,thumb,index,middle,ring,little,dropouts,longest_dropout_s,jitter_mm,frames";

        public string ToCsv()
        {
            var sb = new StringBuilder();
            void Put(float v) => sb.Append(v.ToString("0.###", CultureInfo.InvariantCulture)).Append(',');
            Put(TrackedShare);
            Put(HighConfidenceShare);
            for (int f = 0; f < HandJoints.FingerCount; f++) Put(FingerShare((Finger)f));
            Put(Dropouts);
            Put(LongestDropout);
            Put(JitterMillimetres);
            sb.Append(Frames);
            return sb.ToString();
        }
    }
}
