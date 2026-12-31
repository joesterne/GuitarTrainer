using System;
using System.Collections.Generic;
using UnityEngine;
#if UNITY_ANDROID && !UNITY_EDITOR
using UnityEngine.Android;
#endif

namespace GuitarAR
{
    /// <summary>
    /// One shared microphone for the tuner, recording, jam and teaching, because a device's
    /// microphone can only be opened once. It runs only while something is subscribed.
    /// </summary>
    public sealed class GuitarMicrophone : MonoBehaviour
    {
        const int ClipSeconds = 2;

        static GuitarMicrophone _shared;
        readonly List<Action<float[], int>> _listeners = new List<Action<float[], int>>();
        AudioClip _clip;
        float[] _buffer = Array.Empty<float>();
        int _readPosition;
        bool _asked;

        public static GuitarMicrophone Shared
        {
            get
            {
                if (_shared == null) _shared = new GameObject("Guitar Microphone").AddComponent<GuitarMicrophone>();
                return _shared;
            }
        }

        public bool IsListening => _clip != null;

        /// <summary>Turn off to feed in a recording or a test sound with <see cref="Deliver"/> instead.</summary>
        public bool UsesDevice { get; set; } = true;

        /// <summary>Hands sound to every listener, exactly as if the microphone had picked it up.</summary>
        public void Deliver(float[] samples, int sampleRate)
        {
            foreach (var listener in _listeners.ToArray()) listener(samples, sampleRate);
        }

        /// <summary>
        /// Starts delivering mono samples as (samples, sampleRate) on the main thread. The array is
        /// valid only during the call. Dispose the result to stop.
        /// </summary>
        public IDisposable Listen(Action<float[], int> onSamples)
        {
            _listeners.Add(onSamples);
            return new Subscription(this, onSamples);
        }

        void Update()
        {
            if (_listeners.Count == 0 || !UsesDevice)
            {
                StopCapture();
                _asked = false;
                return;
            }
            if (_clip == null && !TryStart()) return;

            int position = Microphone.GetPosition(null);
            int count = position - _readPosition;
            if (count < 0) count += _clip.samples;
            if (count <= 0) return;

            // AudioClip.GetData wraps around the end of the clip by itself.
            if (_buffer.Length != count) _buffer = new float[count];
            _clip.GetData(_buffer, _readPosition);
            _readPosition = position;
            Deliver(_buffer, _clip.frequency);
        }

        bool TryStart()
        {
#if UNITY_ANDROID && !UNITY_EDITOR
            if (!Permission.HasUserAuthorizedPermission(Permission.Microphone))
            {
                if (!_asked) Permission.RequestUserPermission(Permission.Microphone);
                _asked = true;
                return false;
            }
#endif
            if (Microphone.devices.Length == 0)
            {
                if (!_asked) Debug.LogWarning("No microphone found, so audio features have nothing to hear.");
                _asked = true;
                return false;
            }
            _clip = Microphone.Start(null, true, ClipSeconds, 48000);
            _readPosition = 0;
            return _clip != null;
        }

        void StopCapture()
        {
            if (_clip == null) return;
            Microphone.End(null);
            Destroy(_clip);
            _clip = null;
        }

        void OnApplicationPause(bool paused)
        {
            if (paused) StopCapture();
        }

        void OnDestroy() => StopCapture();

        sealed class Subscription : IDisposable
        {
            GuitarMicrophone _owner;
            readonly Action<float[], int> _listener;

            public Subscription(GuitarMicrophone owner, Action<float[], int> listener)
            {
                _owner = owner;
                _listener = listener;
            }

            public void Dispose()
            {
                if (_owner != null) _owner._listeners.Remove(_listener);
                _owner = null;
            }
        }
    }
}
