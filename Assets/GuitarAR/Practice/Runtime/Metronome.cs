using System;
using System.Collections.Generic;
using GuitarAR.Listening;
using UnityEngine;

namespace GuitarAR.Practice
{
    /// <summary>
    /// Plays clicks at exact times. They are handed to the audio system ahead of time, so a slow frame doesn't
    /// make them stumble. They are pitched so high that the note listener filters them out.
    /// </summary>
    public sealed class Metronome : MonoBehaviour
    {
        /// <summary>Give clicks this many seconds ahead.</summary>
        public const double Ahead = 0.2;

        const int Voices = 6, Rate = 48000;
        const double Drift = 0.0005, Interruption = 0.2;

        readonly AudioSource[] _voices = new AudioSource[Voices];
        readonly double[] _endsAt = new double[Voices];
        readonly AudioClip[] _clips = new AudioClip[3];
        double _clock = double.NaN, _lastUpdate;

        /// <summary>How many clicks were handed to the audio system.</summary>
        internal int Played { get; private set; }

        void Awake()
        {
            for (int i = 0; i < Voices; i++)
            {
                _voices[i] = gameObject.AddComponent<AudioSource>();
                _voices[i].playOnAwake = false;
            }
            _clips[(int)Accent.Beat] = MakeClick(6000f, 0.3f);
            _clips[(int)Accent.Group] = MakeClick(7000f, 0.4f);
            _clips[(int)Accent.Bar] = MakeClick(8000f, 0.6f);
        }

        void OnDestroy()
        {
            foreach (AudioClip clip in _clips) Destroy(clip);
        }

        void Update() => FollowClock();

        /// <summary>
        /// Audio time moves in steps, so the smallest difference is the one read right after a step. The two
        /// clocks also drift apart very slowly.
        /// </summary>
        void FollowClock()
        {
            double now = GuitarListener.Now, difference = now - AudioSettings.dspTime;
            if (double.IsNaN(_clock) || difference - _clock > Interruption) _clock = difference;
            else _clock = Math.Min(difference, _clock + Drift * (now - _lastUpdate));
            _lastUpdate = now;
        }

        public void Play(IReadOnlyList<TimedClick> clicks)
        {
            FollowClock();
            foreach (TimedClick click in clicks)
            {
                double start = Math.Max(AudioSettings.dspTime, click.Time - _clock);
                int voice = 0;
                for (int i = 1; i < Voices; i++)
                    if (_endsAt[i] < _endsAt[voice]) voice = i;
                _voices[voice].clip = _clips[(int)click.Accent];
                _voices[voice].PlayScheduled(start);
                _endsAt[voice] = start + 0.03;
                Played++;
            }
        }

        /// <summary>Takes back clicks that haven't sounded yet.</summary>
        public void Cancel()
        {
            for (int i = 0; i < Voices; i++)
            {
                if (_endsAt[i] > AudioSettings.dspTime) _voices[i].Stop();
                _endsAt[i] = 0;
            }
        }

        static AudioClip MakeClick(float hertz, float volume)
        {
            var samples = new float[Rate / 50];
            for (int i = 0; i < samples.Length; i++)
                samples[i] = volume * Mathf.Sin(2f * Mathf.PI * hertz * i / Rate) * Mathf.Sin(Mathf.PI * i / samples.Length);
            AudioClip clip = AudioClip.Create("Click", samples.Length, 1, Rate, false);
            clip.SetData(samples, 0);
            return clip;
        }
    }
}
