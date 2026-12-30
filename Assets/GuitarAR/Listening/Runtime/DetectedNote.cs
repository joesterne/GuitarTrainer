namespace GuitarAR.Listening
{
    /// <summary>One note that was heard on the guitar.</summary>
    public sealed class DetectedNote
    {
        /// <summary>When the string was struck, in seconds on the listener's clock.</summary>
        public double Time { get; internal set; }
        /// <summary>The pitch heard just after the attack, as a MIDI number with a fraction.</summary>
        public float Pitch { get; internal set; }
        /// <summary>From 0 to 1. Low values mean noise or several strings ringing.</summary>
        public float Clarity { get; internal set; }
        /// <summary>Loudness in decibels below full scale, so always negative.</summary>
        public float Level { get; internal set; }
        /// <summary>
        /// False when the pitch changed but the sound got no louder, as in a hammer-on, pull-off, slide or
        /// bend. A soft pluck during another note can look the same, so treat this as a hint.
        /// </summary>
        public bool Plucked { get; internal set; }
        /// <summary>How long it was heard. Zero until the note has ended.</summary>
        public double Duration { get; internal set; }

        /// <summary>The nearest MIDI note number.</summary>
        public int Midi => Listening.Pitch.Nearest(Pitch);
        /// <summary>How far the pitch is from that note, from -50 to 50.</summary>
        public float Cents => (Pitch - Midi) * 100f;
        public string Name => Listening.Pitch.Name(Midi);
    }

    /// <summary>A continuous pitch reading, about 100 a second while a string sounds. Meant for a tuner.</summary>
    public readonly struct PitchReading
    {
        public readonly double Time;
        public readonly PitchEstimate Estimate;
        public readonly float Level;

        public PitchReading(double time, PitchEstimate estimate, float level)
        {
            Time = time;
            Estimate = estimate;
            Level = level;
        }
    }
}
