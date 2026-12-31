using System;
using UnityEngine;

namespace GuitarAR.Modes.Amp
{
    /// <summary>
    /// Whether the player wears headphones. The headset's own speakers sit beside its microphones, so a
    /// live amp through them would hear itself and squeal.
    /// </summary>
    public static class Headphones
    {
        public enum Kind { None, Wired, Wireless }

        internal static Func<Kind> Override;

#if UNITY_ANDROID && !UNITY_EDITOR
        const int Outputs = 2;
        static AndroidJavaObject _manager;
        static bool _failed;

        public static Kind Now
        {
            get
            {
                if (Override != null) return Override();
                if (_failed) return Kind.None;
                try { return Look(); }
                catch (Exception e)
                {
                    _failed = true;
                    Debug.LogWarning("The amp can't tell whether headphones are plugged in: " + e.Message);
                    return Kind.None;
                }
            }
        }

        static Kind Look()
        {
            if (_manager == null)
            {
                using var player = new AndroidJavaClass("com.unity3d.player.UnityPlayer");
                using var activity = player.GetStatic<AndroidJavaObject>("currentActivity");
                _manager = activity.Call<AndroidJavaObject>("getSystemService", "audio");
            }
            var kind = Kind.None;
            foreach (AndroidJavaObject device in _manager.Call<AndroidJavaObject[]>("getDevices", Outputs))
            {
                using (device)
                {
                    switch (device.Call<int>("getType"))
                    {
                        // Bluetooth is used in preference to a cable, so finding it settles the matter.
                        case 8: case 26: return Kind.Wireless;
                        case 3: case 4: case 11: case 22: kind = Kind.Wired; break;
                    }
                }
            }
            return kind;
        }
#else
        public static Kind Now => Override?.Invoke() ?? Kind.None;
#endif
    }
}
