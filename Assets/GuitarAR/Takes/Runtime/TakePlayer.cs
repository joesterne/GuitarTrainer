using System;
using UnityEngine;

namespace GuitarAR.Takes
{
    /// <summary>
    /// Plays a take's sound from where this object is, and says where in the take it is, so that hands can
    /// follow. Several players can run side by side, one for each layer.
    /// </summary>
    [RequireComponent(typeof(AudioSource))]
    public sealed class TakePlayer : MonoBehaviour
    {
        const float RampSeconds = 0.005f;
        const double FurthestApart = 0.1, AudioTimeout = 0.25;

        readonly object _gate = new object();
        // Shared with the audio thread, under the gate.
        short[] _samples = Array.Empty<short>();
        double _at, _step, _seek = -1.0;
        float _gain, _ramp;
        bool _playing;
        int _calls;

        AudioClip _ones;
        int _outputRate, _callsSeen;
        double _position, _lastCall = double.NegativeInfinity;

        public Take Take { get; private set; }
        public bool IsPlaying => _playing;
        /// <summary>Second in the take, moving evenly from frame to frame.</summary>
        public double Position => _position;

        /// <summary>Raised when the take has played to its end.</summary>
        public event Action Ended;

        void Awake() => Prepare();

        internal void Prepare() => _outputRate = AudioSettings.outputSampleRate > 0 ? AudioSettings.outputSampleRate : 48000;

        void OnEnable()
        {
            StartSource();
            AudioSettings.OnAudioConfigurationChanged += Restart;
        }

        void OnDisable()
        {
            AudioSettings.OnAudioConfigurationChanged -= Restart;
            Pause();
            GetComponent<AudioSource>().Stop();
            Destroy(_ones);
        }

        /// <summary>
        /// The source plays a steady "1", which Unity makes quieter or moves to one ear as the place demands.
        /// The sound is then multiplied by it.
        /// </summary>
        void StartSource()
        {
            var ones = new float[_outputRate];
            Array.Fill(ones, 1f);
            _ones = AudioClip.Create("Take", ones.Length, 1, _outputRate, false);
            _ones.SetData(ones, 0);
            var source = GetComponent<AudioSource>();
            source.clip = _ones;
            source.loop = true;
            source.Play();
        }

        /// <summary>Plugging in headphones stops all sound in Unity, which then has to be started again.</summary>
        void Restart(bool deviceChanged)
        {
            Destroy(_ones);
            Prepare();
            StartSource();
            lock (_gate)
            {
                if (Take != null) _step = (double)Take.SampleRate / _outputRate;
            }
            if (Take != null) Seek(_position);
        }

        /// <summary>Gets a take ready at its start. Null closes the one that was open.</summary>
        public void Open(Take take)
        {
            lock (_gate)
            {
                _playing = false;
                _ramp = 0f;
                _at = 0.0;
                _seek = -1.0;
                _samples = take?.Samples ?? Array.Empty<short>();
                _step = take == null ? 0.0 : (double)take.SampleRate / _outputRate;
                _gain = (take?.Gain ?? 0f) / short.MaxValue;
            }
            Take = take;
            _position = 0.0;
        }

        public void Play()
        {
            if (Take == null) return;
            if (_position >= Take.Seconds) Seek(0.0);
            lock (_gate) _playing = true;
        }

        public void Pause()
        {
            lock (_gate) _playing = false;
        }

        public void Seek(double second)
        {
            if (Take == null) return;
            _position = Math.Clamp(second, 0.0, Take.Seconds);
            lock (_gate) _seek = _position * Take.SampleRate;
        }

        void Update() => Tick(Time.unscaledDeltaTime, Time.realtimeSinceStartupAsDouble);

        internal void Tick(double deltaTime, double now)
        {
            if (Take == null) return;
            int calls;
            double heard;
            lock (_gate)
            {
                calls = _calls;
                heard = _seek >= 0.0 ? -1.0 : _at / Take.SampleRate;
            }
            if (calls != _callsSeen) _lastCall = now;
            _callsSeen = calls;
            if (!_playing) return;

            _position += deltaTime;
            // The sound moves in steps, so follow it gently. Without any sound output, time alone decides.
            if (heard >= 0.0 && now - _lastCall < AudioTimeout)
            {
                double apart = heard - _position;
                _position += Math.Abs(apart) > FurthestApart ? apart : apart * 0.1;
            }
            if (_position < Take.Seconds) return;
            Pause();
            _position = Take.Seconds;
            Ended?.Invoke();
        }

        void OnAudioFilterRead(float[] data, int channels) => Fill(data, channels);

        internal void Fill(float[] data, int channels)
        {
            lock (_gate)
            {
                _calls++;
                float change = 1f / (RampSeconds * _outputRate);
                for (int i = 0; i + channels <= data.Length; i += channels)
                {
                    // Fades out before it stops or jumps, and in again after, because a sudden step clicks.
                    bool audible = _playing && _seek < 0.0;
                    _ramp = audible ? Math.Min(1f, _ramp + change) : Math.Max(0f, _ramp - change);
                    if (_ramp <= 0f && _seek >= 0.0)
                    {
                        _at = _seek;
                        _seek = -1.0;
                    }
                    float sample = 0f;
                    int whole = (int)_at;
                    if (_ramp > 0f && whole + 1 < _samples.Length)
                    {
                        float part = (float)(_at - whole);
                        sample = (_samples[whole] + (_samples[whole + 1] - _samples[whole]) * part) * _gain * _ramp;
                        _at += _step;
                    }
                    for (int c = 0; c < channels; c++) data[i + c] *= sample;
                }
            }
        }
    }

    /// <summary>
    /// Lets the hands of a take stand in for the player's own: give it to <see cref="HandTracker.Source"/>
    /// and the giant hands replay it. To show hands beside the player's own, use <see cref="Take.ReadHand"/>.
    /// </summary>
    public sealed class TakeHands : IHandPoseSource
    {
        readonly TakePlayer _player;
        readonly Func<Pose> _home;

        /// <param name="home">Where the middle of the hands belongs now, facing the way the player faces.</param>
        public TakeHands(TakePlayer player, Func<Pose> home)
        {
            _player = player;
            _home = home;
        }

        public bool IsAvailable => _player != null && _player.Take != null;

        public void Read(HandFrame into) => _player.Take.ReadHand(into.Side, _player.Position, _home(), into);
    }
}
