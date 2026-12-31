using System;
using UnityEngine;

namespace GuitarAR.Modes.Amp
{
    /// <summary>
    /// The sound that comes out of the amp in the room. Its volume and direction follow where the amp
    /// stands, because it plays a steady "1" that Unity places in the room, and multiplies the sound by it.
    /// </summary>
    [RequireComponent(typeof(AudioSource))]
    public sealed class AmpSpeaker : MonoBehaviour
    {
        public enum Source { Off, Phrase, Recording, Live, DelayCheck }

        AmpSound _sound;
        LiveLevel _level;
        float[] _mono = new float[4096];
        AudioClip _ones;
        IAmpInput _input;

        // Written by the main thread before _source, and read by the audio thread after it.
        LiveFeed _feed;
        Phrase _phrase;
        PhraseRecorder _recorder;
        DelayCheck _check;
        volatile int _source;
        volatile float _loudness;
        readonly object _gate = new object();
        AmpSettings _settings;

        /// <summary>Raised when a change of headphones or speakers has stopped what was going on.</summary>
        public event Action Interrupted;

        public int SampleRate { get; private set; }
        public Source Now => (Source)_source;
        /// <summary>How loud the amp is right now, from 0 to about 1.</summary>
        public float Loudness => _loudness;
        public bool InputBroken => _feed != null && _feed.Broken;

        public AmpSettings Settings
        {
            get => _settings;
            set { lock (_gate) _settings = value; }
        }

        void Awake() => Prepare(AudioSettings.outputSampleRate);

        internal void Prepare(int sampleRate)
        {
            SampleRate = sampleRate > 0 ? sampleRate : 48000;
            _sound = new AmpSound(SampleRate);
        }

        void OnEnable()
        {
            var source = GetComponent<AudioSource>();
            var ones = new float[SampleRate];
            Array.Fill(ones, 1f);
            _ones = AudioClip.Create("Amp", ones.Length, 1, SampleRate, false);
            _ones.SetData(ones, 0);
            source.clip = _ones;
            source.loop = true;
            source.Play();
            AudioSettings.OnAudioConfigurationChanged += Restart;
        }

        void OnDisable()
        {
            AudioSettings.OnAudioConfigurationChanged -= Restart;
            Stop();
            GetComponent<AudioSource>().Stop();
            Destroy(_ones);
        }

        /// <summary>Plugging in headphones can stop all sound in Unity, which then has to be started again.</summary>
        void Restart(bool deviceChanged)
        {
            bool busy = Now != Source.Off;
            Stop();
            if (AudioSettings.outputSampleRate != SampleRate) enabled = false;
            if (!enabled)
            {
                Prepare(AudioSettings.outputSampleRate);
                enabled = true;
            }
            else GetComponent<AudioSource>().Play();
            if (busy) Interrupted?.Invoke();
        }

        public void Stop()
        {
            lock (_gate) _source = (int)Source.Off;
            _input?.Dispose();
            _input = null;
            _feed = null;
        }

        public void Play(Phrase phrase)
        {
            Stop();
            phrase.Restart();
            _phrase = phrase;
            Begin(Source.Phrase);
        }

        public PhraseRecorder Record()
        {
            Stop();
            _recorder = new PhraseRecorder(SampleRate);
            Listen();
            Begin(Source.Recording);
            return _recorder;
        }

        public void PlayLive()
        {
            Stop();
            _level = new LiveLevel(SampleRate);
            Listen();
            Begin(Source.Live);
        }

        public DelayCheck CheckDelay()
        {
            Stop();
            _check = new DelayCheck(SampleRate);
            Listen();
            Begin(Source.DelayCheck);
            return _check;
        }

        void Listen()
        {
            _input = AmpInput.Open(SampleRate);
            _feed = new LiveFeed(_input, SampleRate);
        }

        void Begin(Source source)
        {
            lock (_gate) _source = (int)source;
        }

        /// <summary>Tests run the amp themselves, and two threads at once would mix up its sound.</summary>
        internal volatile bool Detached;

        void OnAudioFilterRead(float[] data, int channels)
        {
            if (Detached) Array.Clear(data, 0, data.Length);
            else Fill(data, channels);
        }

        internal void Fill(float[] data, int channels)
        {
            int frames = data.Length / channels;
            if (_mono.Length < frames) _mono = new float[frames];
            // Held for well under a millisecond, and by the main thread only to change a few fields.
            lock (_gate)
            {
                switch ((Source)_source)
                {
                    case Source.Phrase:
                        _phrase.Read(_mono, frames);
                        break;
                    case Source.Live:
                        _feed.Read(_mono, frames);
                        _level.Process(_mono, frames);
                        break;
                    case Source.Recording:
                        // Silent while it records, so that it can't record itself.
                        _feed.Read(_mono, frames);
                        _recorder.Process(_mono, frames);
                        Array.Clear(_mono, 0, frames);
                        break;
                    case Source.DelayCheck:
                        _feed.Read(_mono, frames);
                        _check.Process(_mono, frames);
                        break;
                    default:
                        Array.Clear(_mono, 0, frames);
                        break;
                }
                if (_source != (int)Source.DelayCheck) _sound.Process(_mono, frames, _settings);
            }

            float peak = 0;
            for (int i = 0; i < frames; i++)
            {
                float s = _mono[i];
                peak = MathF.Max(peak, MathF.Abs(s));
                for (int c = 0; c < channels; c++) data[i * channels + c] *= s;
            }
            _loudness = MathF.Max(peak, _loudness * MathF.Exp(-frames / (SampleRate * 0.12f)));
        }
    }
}
