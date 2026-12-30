using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace GuitarAR
{
    /// <summary>
    /// Where the real guitar's neck is, and where each string and fret falls on it.
    ///
    /// Pose convention: the origin is the middle of the nut on the fretboard surface, forward (+Z)
    /// points along the neck towards the bridge, up (+Y) points out of the fretboard towards the
    /// player's fingertips. Strings are numbered as guitarists do: 1 is the thinnest.
    /// </summary>
    [Serializable]
    public struct GuitarNeckShape
    {
        [Tooltip("Nut to bridge saddle, in metres. 0.648 is a common full-size length.")]
        public float ScaleLength;
        [Tooltip("Distance between the outer strings at the nut, in metres.")]
        public float StringSpreadAtNut;
        [Tooltip("Distance between the outer strings at the bridge, in metres.")]
        public float StringSpreadAtBridge;
        public int StringCount;
        public int FretCount;
        [Tooltip("For a left-handed guitar. String 1 is then on the +X side instead of the -X side.")]
        public bool LeftHanded;

        public static GuitarNeckShape Standard => new GuitarNeckShape
        {
            ScaleLength = 0.648f, StringSpreadAtNut = 0.036f, StringSpreadAtBridge = 0.052f,
            StringCount = 6, FretCount = 22
        };

        /// <summary>Distance from the nut to a fret wire, in equal temperament. Fret 0 is the nut.</summary>
        public float FretDistance(float fret) => ScaleLength * (1f - Mathf.Pow(2f, -fret / 12f));

        /// <summary>Where a fingertip belongs for a note, in neck space: just behind the fret wire.</summary>
        public Vector3 NotePosition(int stringNumber, int fret)
        {
            float z = fret <= 0 ? 0f : Mathf.Lerp(FretDistance(fret - 1), FretDistance(fret), 0.7f);
            float spread = Mathf.Lerp(StringSpreadAtNut, StringSpreadAtBridge, z / ScaleLength);
            float across = StringCount < 2 ? 0f : (stringNumber - 1) / (StringCount - 1f) - 0.5f;
            float x = across * spread;
            return new Vector3(LeftHanded ? -x : x, 0f, z);
        }
    }

    /// <summary>Something to show on the neck.</summary>
    [Serializable]
    public struct FretNote
    {
        [Tooltip("1 is the thinnest string.")] public int String;
        [Tooltip("0 is an open string.")] public int Fret;
        [Tooltip("The finger to use. Leave empty for open strings, or when it doesn't matter.")] public Finger? Finger;
        [Tooltip("The string should not sound. Fret is then ignored.")] public bool Muted;

        public FretNote(int stringNumber, int fret, Finger? finger = null)
        {
            String = stringNumber;
            Fret = fret;
            Finger = finger;
            Muted = false;
        }

        public static FretNote Mute(int stringNumber) => new FretNote(stringNumber, 0) { Muted = true };
    }

    /// <summary>
    /// Shared result of locating the neck. One calibration feature publishes here, and the fret
    /// overlay, teaching and anything else read from here, so the player only calibrates once.
    /// </summary>
    public sealed class GuitarNeck
    {
        public GuitarNeckShape Shape = GuitarNeckShape.Standard;

        /// <summary>World pose of the neck. Only meaningful while <see cref="IsLocated"/> is true.</summary>
        public Pose Pose { get; private set; } = Pose.identity;

        public bool IsLocated { get; private set; }

        public event Action Changed;

        public void Publish(Pose pose)
        {
            Pose = pose;
            IsLocated = true;
            Changed?.Invoke();
        }

        public void MarkLost()
        {
            if (!IsLocated) return;
            IsLocated = false;
            Changed?.Invoke();
        }

        /// <summary>What a mode has asked to have drawn on the real neck, or null when none has.</summary>
        public IReadOnlyList<FretNote> Notes { get; private set; }

        public event Action NotesChanged;

        /// <summary>
        /// Asks the fret overlay to draw these notes instead of its own chords. Replaces the previous
        /// request. Pass null when done, and always in OnExit.
        /// </summary>
        public void ShowNotes(IEnumerable<FretNote> notes)
        {
            Notes = notes?.ToArray();
            NotesChanged?.Invoke();
        }

        public Vector3 NoteWorldPosition(int stringNumber, int fret) =>
            Pose.position + Pose.rotation * Shape.NotePosition(stringNumber, fret);
    }
}
