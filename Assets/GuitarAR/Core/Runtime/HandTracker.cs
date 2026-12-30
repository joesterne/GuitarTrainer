using System;
using UnityEngine;

namespace GuitarAR
{
    /// <summary>
    /// The one place to get the player's hands. Reads the active source once per frame, late
    /// enough that the Meta SDK has finished moving its skeletons, then filters the result.
    /// </summary>
    [DefaultExecutionOrder(200)]
    public sealed class HandTracker : MonoBehaviour
    {
        [SerializeField] HandFrameFilter.Settings filter = HandFrameFilter.Settings.Default;

        readonly HandFrame[] _raw = { new HandFrame(Side.Left), new HandFrame(Side.Right) };
        readonly HandFrame[] _smooth = { new HandFrame(Side.Left), new HandFrame(Side.Right) };
        readonly HandFrameFilter[] _filters = { new HandFrameFilter(), new HandFrameFilter() };
        IHandPoseSource _source;

        /// <summary>Raised after both hands have been updated for the frame.</summary>
        public event Action FrameUpdated;

        public IHandPoseSource Source
        {
            get => _source;
            set
            {
                if (ReferenceEquals(_source, value)) return;
                _source = value;
                foreach (var f in _filters) f.Reset();
            }
        }

        /// <summary>Steadied hand, for anything drawn.</summary>
        public HandFrame Get(Side side) => _smooth[(int)side];

        /// <summary>Hand exactly as the headset reported it, for measuring and recording.</summary>
        public HandFrame GetRaw(Side side) => _raw[(int)side];

        void LateUpdate()
        {
            for (int i = 0; i < 2; i++)
            {
                HandFrame raw = _raw[i];
                raw.Time = Time.unscaledTimeAsDouble;
                if (_source != null && _source.IsAvailable)
                {
                    _source.Read(raw);
                }
                else
                {
                    raw.IsTracked = false;
                    raw.IsHighConfidence = false;
                    Array.Clear(raw.FingerHighConfidence, 0, HandJoints.FingerCount);
                }
                _filters[i].Tuning = filter;
                _filters[i].Apply(raw, _smooth[i]);
            }
            FrameUpdated?.Invoke();
        }
    }
}
