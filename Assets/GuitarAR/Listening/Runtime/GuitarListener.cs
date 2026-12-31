using System;
using UnityEngine;

namespace GuitarAR.Listening
{
    /// <summary>
    /// Listens to the guitar through the shared microphone. Create one in a mode's OnEnter and
    /// dispose it in OnExit. All events arrive on the main thread.
    /// </summary>
    public sealed class GuitarListener : IDisposable
    {
        const string DelayKey = "GuitarAR.Listening.InputDelay";

        readonly NoteTracker _tracker;
        readonly StreamClock _clock = new StreamClock();
        readonly IDisposable _subscription;

        public event Action<DetectedNote> NoteStarted
        {
            add => _tracker.NoteStarted += value;
            remove => _tracker.NoteStarted -= value;
        }

        public event Action<DetectedNote> NoteEnded
        {
            add => _tracker.NoteEnded += value;
            remove => _tracker.NoteEnded -= value;
        }

        public event Action<PitchReading> PitchRead
        {
            add => _tracker.PitchRead += value;
            remove => _tracker.PitchRead -= value;
        }

        /// <param name="lowest">The lowest pitch to listen for, in hertz. Only a tuner needs less than the default.</param>
        public GuitarListener(GuitarMicrophone microphone, float lowest = 70f)
        {
            _tracker = new NoteTracker(lowest);
            _subscription = microphone.Listen(OnSamples);
        }

        /// <summary>The clock that all note times use. Schedule expected notes on it.</summary>
        public static double Now => Time.realtimeSinceStartupAsDouble;

        /// <summary>
        /// Seconds between a beat that the player hears and the moment their matching note reaches the app.
        /// Differs per device, is measured by the listening check, and is subtracted from every note's time.
        /// </summary>
        public static double InputDelay
        {
            get => PlayerPrefs.GetFloat(DelayKey, 0f);
            set
            {
                PlayerPrefs.SetFloat(DelayKey, (float)value);
                PlayerPrefs.Save();
            }
        }

        public NoteTracker Tracker => _tracker;

        void OnSamples(float[] samples, int rate)
        {
            if (_clock.Add(samples.Length, rate, Now)) _tracker.Reset();
            _tracker.TimeOffset = _clock.StreamStart - InputDelay;
            _tracker.Process(samples, rate);
        }

        public void Dispose() => _subscription.Dispose();
    }

    /// <summary>
    /// Works out when a sample was recorded. Sound arrives in uneven lumps, once a frame at most, so
    /// arrival times jitter by tens of milliseconds, but the number of samples is exact.
    /// </summary>
    internal sealed class StreamClock
    {
        const double Drift = 0.0005;               // Lets the estimate follow a microphone that runs slightly slow.
        const double Interruption = 0.5;

        double _received, _lastArrival;
        bool _started;

        /// <summary>When the first sample was recorded, judged by the promptest arrivals.</summary>
        public double StreamStart { get; private set; }

        /// <summary>Returns true when the stream was interrupted, so that earlier sound no longer connects.</summary>
        public bool Add(int count, int rate, double now)
        {
            double duration = (double)count / rate;
            double start = now - _received - duration;
            bool interrupted = _started && start - StreamStart > Interruption;
            if (!_started || interrupted)
            {
                _received = 0.0;
                StreamStart = now - duration;
                _started = true;
            }
            else
            {
                StreamStart = Math.Min(start, StreamStart + Drift * (now - _lastArrival));
            }
            _received += duration;
            _lastArrival = now;
            return interrupted;
        }
    }
}
