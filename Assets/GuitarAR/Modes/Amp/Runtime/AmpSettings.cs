using System;

namespace GuitarAR.Modes.Amp
{
    public enum Knob { Gain, Bass, Middle, Treble, Reverb, Volume }

    /// <summary>The speaker colours the sound as much as the amp does. None suits an acoustic guitar.</summary>
    public enum Speaker { Small, Big, None }

    /// <summary>Where every knob stands, from 0 to 1. In the middle, the three tone knobs change nothing.</summary>
    [Serializable]
    public struct AmpSettings
    {
        public const int Knobs = 6;

        public float gain, bass, middle, treble, reverb, volume;
        public Speaker speaker;

        public AmpSettings(float gain, float bass, float middle, float treble, float reverb, float volume, Speaker speaker)
        {
            this.gain = gain;
            this.bass = bass;
            this.middle = middle;
            this.treble = treble;
            this.reverb = reverb;
            this.volume = volume;
            this.speaker = speaker;
        }

        public float this[Knob knob]
        {
            readonly get => knob switch
            {
                Knob.Gain => gain, Knob.Bass => bass, Knob.Middle => middle,
                Knob.Treble => treble, Knob.Reverb => reverb, _ => volume
            };
            set
            {
                value = float.IsNaN(value) ? 0 : Math.Clamp(value, 0f, 1f);
                switch (knob)
                {
                    case Knob.Gain: gain = value; break;
                    case Knob.Bass: bass = value; break;
                    case Knob.Middle: middle = value; break;
                    case Knob.Treble: treble = value; break;
                    case Knob.Reverb: reverb = value; break;
                    default: volume = value; break;
                }
            }
        }

        /// <summary>Settings from an old or damaged save, made safe to use.</summary>
        public AmpSettings Checked()
        {
            AmpSettings safe = this;
            for (int i = 0; i < Knobs; i++) safe[(Knob)i] = this[(Knob)i];
            if (!Enum.IsDefined(typeof(Speaker), safe.speaker)) safe.speaker = Speaker.Small;
            return safe;
        }

        public static readonly string[] PresetNames = { "Clean", "Crunch", "Lead", "Acoustic" };

        /// <summary>A ready-made sound. Volume is left out of it, so choosing one never makes the amp suddenly loud.</summary>
        public static AmpSettings Preset(int index, float volume) => index switch
        {
            0 => new AmpSettings(0.12f, 0.50f, 0.45f, 0.60f, 0.30f, volume, Speaker.Small),
            1 => new AmpSettings(0.50f, 0.50f, 0.60f, 0.55f, 0.20f, volume, Speaker.Small),
            2 => new AmpSettings(0.85f, 0.55f, 0.65f, 0.55f, 0.35f, volume, Speaker.Big),
            _ => new AmpSettings(0.00f, 0.45f, 0.45f, 0.55f, 0.25f, volume, Speaker.None)
        };
    }
}
