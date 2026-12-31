using System;
using System.Runtime.InteropServices;
using System.Threading;
using UnityEngine;

namespace GuitarAR.Modes.Amp
{
    /// <summary>Plain guitar sound, read by the audio thread.</summary>
    public interface IAmpInput : IDisposable
    {
        /// <summary>Copies up to <paramref name="count"/> new samples, without waiting for more. -1 means it broke.</summary>
        int Read(float[] into, int count);
    }

    public static class AmpInput
    {
        public enum Permit { Allowed, Asking, Refused }

        /// <summary>Tests put their own sound here.</summary>
        internal static Func<int, IAmpInput> Override;

        /// <summary>
        /// Opens the quickest way to the microphone. It is separate from the shared GuitarMicrophone, which
        /// delivers once per picture and so adds delay. If it can't be opened, the shared one is used.
        /// </summary>
        public static IAmpInput Open(int sampleRate)
        {
            if (Override != null) return Override(sampleRate);
#if UNITY_ANDROID && !UNITY_EDITOR
            try { return new QuickMicrophone(sampleRate); }
            catch (Exception e) { Debug.LogWarning("The amp can't open the quick microphone, so its delay is longer: " + e.Message); }
#endif
            return new SharedMicrophone(sampleRate);
        }

#if UNITY_ANDROID && !UNITY_EDITOR
        static bool _asked, _refused;

        public static Permit Permission
        {
            get
            {
                if (UnityEngine.Android.Permission.HasUserAuthorizedPermission(UnityEngine.Android.Permission.Microphone)) return Permit.Allowed;
                return _refused ? Permit.Refused : Permit.Asking;
            }
        }

        public static void Ask()
        {
            if (Permission == Permit.Allowed || (_asked && !_refused)) return;
            _asked = true;
            _refused = false;
            var answers = new UnityEngine.Android.PermissionCallbacks();
            answers.PermissionDenied += _ => _refused = true;
            answers.PermissionGranted += _ => _refused = false;
            UnityEngine.Android.Permission.RequestUserPermission(UnityEngine.Android.Permission.Microphone, answers);
        }
#else
        public static Permit Permission => Permit.Allowed;
        public static void Ask() { }
#endif
    }

    /// <summary>A queue with one writer and one reader, on different threads, that needs no lock.</summary>
    internal sealed class SampleQueue
    {
        readonly float[] _data;
        long _written, _read;

        public SampleQueue(int capacity) => _data = new float[capacity];

        public int Count => (int)(Volatile.Read(ref _written) - Volatile.Read(ref _read));

        public void Write(float[] from, int count)
        {
            long at = _written;
            count = Math.Min(count, _data.Length - Count);
            for (int i = 0; i < count; i++) _data[(at + i) % _data.Length] = from[i];
            Volatile.Write(ref _written, at + count);
        }

        public int Read(float[] into, int from, int count)
        {
            long at = _read;
            count = Math.Min(count, Count);
            for (int i = 0; i < count; i++) into[from + i] = _data[(at + i) % _data.Length];
            Volatile.Write(ref _read, at + count);
            return count;
        }

        public float Peek(int ahead) => _data[(_read + ahead) % _data.Length];

        public void Skip(int count) => Volatile.Write(ref _read, _read + Math.Min(count, Count));
    }

    /// <summary>The shared microphone. Works everywhere, but slowly.</summary>
    internal sealed class SharedMicrophone : IAmpInput
    {
        readonly SampleQueue _queue;
        readonly IDisposable _listening;
        readonly int _rate;
        float[] _resampled = new float[8192];
        double _at;
        float _last;

        public SharedMicrophone(int sampleRate)
        {
            _rate = sampleRate;
            _queue = new SampleQueue(sampleRate);
            _listening = GuitarMicrophone.Shared.Listen(Receive);
        }

        internal void Receive(float[] samples, int rate)
        {
            if (rate == _rate)
            {
                _queue.Write(samples, samples.Length);
                return;
            }
            double step = rate / (double)_rate;
            int needed = (int)(samples.Length / step) + 2, made = 0;
            if (_resampled.Length < needed) _resampled = new float[needed];
            // Position 0 is the last sample of the previous delivery.
            for (; _at < samples.Length; _at += step)
            {
                int i = (int)_at;
                float a = i == 0 ? _last : samples[i - 1], b = samples[i];
                _resampled[made++] = a + (b - a) * (float)(_at - i);
            }
            _at -= samples.Length;
            _last = samples[samples.Length - 1];
            _queue.Write(_resampled, made);
        }

        public int Read(float[] into, int count) => _queue.Read(into, 0, count);

        public void Dispose() => _listening.Dispose();
    }

#if UNITY_ANDROID && !UNITY_EDITOR
    /// <summary>Android's own low-latency audio (AAudio), read directly from the audio thread.</summary>
    internal sealed class QuickMicrophone : IAmpInput
    {
        const string Library = "aaudio";
        const int Input = 1, Float = 2, LowLatency = 12, Exclusive = 0;
        // For speech recognition, so with little processing. On Quest 3 the "unprocessed" one is silent,
        // and the one for calls is slower and removes sound that isn't speech.
        const int VoiceRecognition = 6;

        [DllImport(Library)] static extern int AAudio_createStreamBuilder(out IntPtr builder);
        [DllImport(Library)] static extern void AAudioStreamBuilder_setDirection(IntPtr builder, int direction);
        [DllImport(Library)] static extern void AAudioStreamBuilder_setPerformanceMode(IntPtr builder, int mode);
        [DllImport(Library)] static extern void AAudioStreamBuilder_setSharingMode(IntPtr builder, int mode);
        [DllImport(Library)] static extern void AAudioStreamBuilder_setFormat(IntPtr builder, int format);
        [DllImport(Library)] static extern void AAudioStreamBuilder_setChannelCount(IntPtr builder, int channels);
        [DllImport(Library)] static extern void AAudioStreamBuilder_setSampleRate(IntPtr builder, int rate);
        [DllImport(Library)] static extern void AAudioStreamBuilder_setInputPreset(IntPtr builder, int preset);
        [DllImport(Library)] static extern int AAudioStreamBuilder_openStream(IntPtr builder, out IntPtr stream);
        [DllImport(Library)] static extern int AAudioStreamBuilder_delete(IntPtr builder);
        [DllImport(Library)] static extern int AAudioStream_getSampleRate(IntPtr stream);
        [DllImport(Library)] static extern int AAudioStream_getFormat(IntPtr stream);
        [DllImport(Library)] static extern int AAudioStream_getChannelCount(IntPtr stream);
        [DllImport(Library)] static extern int AAudioStream_getPerformanceMode(IntPtr stream);
        [DllImport(Library)] static extern int AAudioStream_getFramesPerBurst(IntPtr stream);
        [DllImport(Library)] static extern int AAudioStream_requestStart(IntPtr stream);
        [DllImport(Library)] static extern int AAudioStream_requestStop(IntPtr stream);
        [DllImport(Library)] static extern int AAudioStream_close(IntPtr stream);
        [DllImport(Library)] static extern int AAudioStream_read(IntPtr stream, [Out] float[] into, int frames, long waitNanoseconds);

        // Only ever contended while closing, when a missed moment of sound doesn't matter.
        readonly object _gate = new object();
        IntPtr _stream;

        public QuickMicrophone(int sampleRate)
        {
            Check(AAudio_createStreamBuilder(out IntPtr builder), "create");
            try
            {
                AAudioStreamBuilder_setDirection(builder, Input);
                AAudioStreamBuilder_setPerformanceMode(builder, LowLatency);
                AAudioStreamBuilder_setSharingMode(builder, Exclusive);
                AAudioStreamBuilder_setFormat(builder, Float);
                AAudioStreamBuilder_setChannelCount(builder, 1);
                AAudioStreamBuilder_setSampleRate(builder, sampleRate);
                AAudioStreamBuilder_setInputPreset(builder, VoiceRecognition);
                Check(AAudioStreamBuilder_openStream(builder, out _stream), "open");
            }
            finally { AAudioStreamBuilder_delete(builder); }

            int rate = AAudioStream_getSampleRate(_stream), format = AAudioStream_getFormat(_stream), channels = AAudioStream_getChannelCount(_stream);
            int started = rate == sampleRate && format == Float && channels == 1 ? AAudioStream_requestStart(_stream) : -1;
            if (started < 0)
            {
                Dispose();
                throw new InvalidOperationException($"microphone gave {rate} Hz, format {format}, {channels} channels, start {started}");
            }
            Debug.Log($"GUITAR_AR_AMP microphone {rate} Hz, burst {AAudioStream_getFramesPerBurst(_stream)}, mode {AAudioStream_getPerformanceMode(_stream)}");
        }

        static void Check(int result, string step)
        {
            if (result < 0) throw new InvalidOperationException($"could not {step} it (error {result})");
        }

        public int Read(float[] into, int count)
        {
            if (!Monitor.TryEnter(_gate)) return 0;
            try
            {
                if (_stream == IntPtr.Zero) return -1;
                int read = AAudioStream_read(_stream, into, count, 0);
                return read < 0 ? -1 : read;
            }
            finally { Monitor.Exit(_gate); }
        }

        public void Dispose()
        {
            lock (_gate)
            {
                if (_stream == IntPtr.Zero) return;
                AAudioStream_requestStop(_stream);
                AAudioStream_close(_stream);
                _stream = IntPtr.Zero;
            }
        }
    }
#endif

    /// <summary>
    /// Evens out sound that arrives in uneven portions, while keeping as little of it waiting as possible,
    /// because everything that waits is heard later.
    /// </summary>
    internal sealed class LiveFeed
    {
        const int Blend = 96;

        readonly IAmpInput _input;
        readonly SampleQueue _queue;
        readonly float[] _arriving = new float[4096];
        readonly int _rate;
        int _spare, _least = int.MaxValue, _sinceCheck;
        bool _flowing;

        /// <summary>True once the microphone has gone, for instance because headphones were plugged in.</summary>
        public volatile bool Broken;

        internal int Waiting => _queue.Count;

        public LiveFeed(IAmpInput input, int sampleRate)
        {
            _input = input;
            _rate = sampleRate;
            _queue = new SampleQueue(sampleRate);
            _spare = sampleRate / 250;
        }

        public void Read(float[] into, int count)
        {
            int got;
            while ((got = _input.Read(_arriving, _arriving.Length)) > 0) _queue.Write(_arriving, got);
            if (got < 0) Broken = true;

            int waiting = _queue.Count;
            if (!_flowing)
            {
                if (waiting < count + _spare)
                {
                    Array.Clear(into, 0, count);
                    return;
                }
                _queue.Skip(waiting - count - _spare);
                _flowing = true;
                _least = int.MaxValue;
                _sinceCheck = 0;
            }
            else if (waiting < count)
            {
                // Ran dry, so from now on keep a little more in hand, up to a limit.
                int some = _queue.Read(into, 0, count);
                for (int i = 0; i < some; i++) into[i] *= 1 - i / (float)some;
                Array.Clear(into, some, count - some);
                _spare = Math.Min(_spare + _rate / 250, _rate / 20);
                _flowing = false;
                return;
            }

            _least = Math.Min(_least, _queue.Count - count);
            _sinceCheck += count;
            if (_sinceCheck >= _rate)
            {
                // More than needed was waiting for a whole second. Drop it, blending over the cut.
                int extra = _least - _spare;
                _sinceCheck = 0;
                _least = int.MaxValue;
                if (extra > _rate / 500 && count >= Blend && _queue.Count >= count + extra)
                {
                    for (int i = 0; i < Blend; i++)
                    {
                        float part = i / (float)Blend;
                        into[i] = _queue.Peek(i) * (1 - part) + _queue.Peek(i + extra) * part;
                    }
                    _queue.Skip(extra + Blend);
                    _queue.Read(into, Blend, count - Blend);
                    return;
                }
            }
            _queue.Read(into, 0, count);
        }
    }

    /// <summary>
    /// Brings a live guitar to the loudness that the amp expects, however far it is from the microphone.
    /// Turns down at once and up slowly, and never while only the room is heard.
    /// </summary>
    internal sealed class LiveLevel
    {
        const float Wanted = 0.5f, Most = 20f, Room = 0.004f;
        readonly float _rate;
        float _gain = 4;

        public LiveLevel(int sampleRate) => _rate = sampleRate;

        public void Process(float[] samples, int count)
        {
            float peak = 0;
            for (int i = 0; i < count; i++) peak = MathF.Max(peak, MathF.Abs(samples[i]));
            float before = _gain;
            if (peak * _gain > Wanted) _gain = Wanted / peak;
            else if (peak > Room) _gain = MathF.Min(Most, _gain * MathF.Pow(10, count / _rate * 2 / 20));
            for (int i = 0; i < count; i++) samples[i] *= before + (_gain - before) * MathF.Min(1, i / 64f);
        }
    }
}
