using System;
using System.Globalization;

namespace GuitarAR.Takes
{
    /// <summary>What a list of takes needs to know. Saved as take.json beside the sound and the hands.</summary>
    [Serializable]
    public sealed class TakeInfo
    {
        public int version = 1;
        public string id = Guid.NewGuid().ToString("N");
        public string recordedAt = "";
        public float seconds;

        /// <summary>
        /// How long sound took to get from the string into the app, in seconds. Hands arrive sooner, so
        /// replaying shows them this much later. Kept with the take because devices differ.
        /// </summary>
        public float soundDelay;

        /// <summary>False when no playing stood out from the noise of the room.</summary>
        public bool guitarHeard;

        /// <summary>Where the take is saved, or null if it isn't.</summary>
        [NonSerialized] public string Folder;

        /// <summary>In the time zone of the device that asks.</summary>
        public DateTime RecordedAt
        {
            get => DateTime.TryParse(recordedAt, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out DateTime t) ? t.ToLocalTime() : default;
            set => recordedAt = value.ToUniversalTime().ToString("o", CultureInfo.InvariantCulture);
        }
    }

    /// <summary>One recording: the guitar's sound, and the hands that played it. Second 0 is the first sample.</summary>
    public sealed class Take
    {
        const float WantedPeak = 0.7f, MostGain = 12f;

        public TakeInfo Info { get; }
        /// <summary>Mono sound, exactly as the microphone heard it.</summary>
        public short[] Samples { get; }
        public int SampleRate { get; }
        public HandTrack Hands { get; }

        /// <summary>Multiply the samples by this to hear a quiet guitar well.</summary>
        public float Gain { get; }

        public double Seconds => (double)Samples.Length / SampleRate;

        public Take(TakeInfo info, short[] samples, int sampleRate, HandTrack hands)
        {
            if (sampleRate <= 0) throw new ArgumentOutOfRangeException(nameof(sampleRate));
            Info = info;
            Samples = samples;
            SampleRate = sampleRate;
            Hands = hands;
            int peak = 1;
            foreach (short s in samples) peak = Math.Max(peak, Math.Abs((int)s));
            Gain = Math.Min(MostGain, WantedPeak * short.MaxValue / peak);
        }

        /// <summary>Fills in a hand as it was while the sound at <paramref name="second"/> was played.</summary>
        public void ReadHand(Side side, double second, UnityEngine.Pose home, HandFrame into) =>
            Hands.Read(side, second - Info.soundDelay, home, into);
    }
}
