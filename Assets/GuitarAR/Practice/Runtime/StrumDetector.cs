using System;
using GuitarAR.Listening;

namespace GuitarAR.Practice
{
    /// <summary>
    /// Notices that strings were struck, without knowing which. The note listener stays silent about chords,
    /// because they have no single pitch, but its level readings still jump.
    /// </summary>
    public sealed class StrumDetector
    {
        const int Readings = 8;                    // 80 ms.
        const float RiseDb = 5f;
        const double Silence = 0.05, DeadTime = 0.12;

        readonly float[] _levels = new float[Readings];
        int _count;
        double _lastReading = double.NegativeInfinity, _lastStrum = double.NegativeInfinity;

        /// <summary>The time at which it was struck.</summary>
        public event Action<double> Strummed;

        /// <summary>Pass on every reading from GuitarListener.PitchRead. There are none while it is quiet.</summary>
        public void Hear(PitchReading reading)
        {
            bool wasQuiet = reading.Time - _lastReading > Silence;
            _lastReading = reading.Time;
            if (wasQuiet) _count = 0;
            float lowest = float.MaxValue;
            for (int i = 0; i < Math.Min(_count, Readings); i++) lowest = Math.Min(lowest, _levels[i]);
            _levels[_count++ % Readings] = reading.Level;
            if (!wasQuiet && reading.Level < lowest + RiseDb) return;
            if (reading.Time - _lastStrum < DeadTime) return;
            _lastStrum = reading.Time;
            Strummed?.Invoke(reading.Time);
        }
    }
}
