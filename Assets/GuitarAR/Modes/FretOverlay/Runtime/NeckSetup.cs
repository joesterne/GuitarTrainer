using System;
using System.IO;
using UnityEngine;

namespace GuitarAR.Modes.FretOverlay
{
    /// <summary>
    /// What is remembered between sessions, so that a guitar with stickers is only set up once.
    /// Sticker positions are relative to the neck.
    /// </summary>
    [Serializable]
    public sealed class NeckSetup
    {
        [Serializable]
        public struct Sticker
        {
            public int Id;
            public Vector3 Position;
            public Quaternion Rotation;
        }

        public float ScaleLength = GuitarNeckShape.Standard.ScaleLength;
        public bool LeftHanded;
        public GuitarKind Style;
        public Sticker[] Stickers = Array.Empty<Sticker>();

        public void SetStickers(StickerLayout layout)
        {
            Stickers = new Sticker[layout.Stickers.Count];
            int i = 0;
            foreach (var pair in layout.Stickers)
            {
                Pose pose = pair.Value.ToPose();
                Stickers[i++] = new Sticker { Id = pair.Key, Position = pose.position, Rotation = pose.rotation };
            }
        }

        public StickerLayout ToLayout()
        {
            var layout = new StickerLayout();
            foreach (Sticker s in Stickers)
                if (s.Id >= 0 && s.Id < StickerCode.Codes.Length) layout.Stickers[s.Id] = new Rigid(new Pose(s.Position, s.Rotation));
            return layout;
        }

        public static string DefaultPath => Path.Combine(Application.persistentDataPath, "neck-setup.json");

        public static NeckSetup Load(string path)
        {
            try
            {
                if (File.Exists(path)) return JsonUtility.FromJson<NeckSetup>(File.ReadAllText(path)) ?? new NeckSetup();
            }
            catch (Exception e)
            {
                Debug.LogWarning("Could not read the saved neck setup, so it has to be done again: " + e.Message);
            }
            return new NeckSetup();
        }

        public bool Save(string path)
        {
            try
            {
                File.WriteAllText(path, JsonUtility.ToJson(this, true));
                return true;
            }
            catch (Exception e)
            {
                Debug.LogWarning("Could not save the neck setup: " + e.Message);
                return false;
            }
        }
    }
}
