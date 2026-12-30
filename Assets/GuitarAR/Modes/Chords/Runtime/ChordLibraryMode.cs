using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using GuitarAR.Hands;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace GuitarAR.Modes.Chords
{
    /// <summary>
    /// The player picks a chord, and the giant fretting hand across the room forms it. If the fret overlay is
    /// open too, the same notes light up on the real guitar.
    /// </summary>
    public sealed class ChordLibraryMode : PracticeMode
    {
        const string LeftHandedKey = "GuitarAR.Chords.LeftHanded";

        [SerializeField, Tooltip("In the order of Chord.RootNames.")] Button[] roots;
        [SerializeField, Tooltip("In the order of ChordType.")] Button[] types;
        [SerializeField] Button previous, next, whoseHands, handedness;
        [SerializeField] TMP_Text details, fingering;
        [SerializeField] Material handMaterial, neckMaterial;
        [SerializeField, Tooltip("Where the panel sits relative to the player's head: beyond the guitar, and below the giant hands.")]
        Vector3 panelOffset = new Vector3(-0.05f, -0.33f, 0.50f);

        static readonly Color Off = new Color(0.20f, 0.22f, 0.28f), On = new Color(0.16f, 0.50f, 0.38f);

        ChordDisplay _display;
        GuitarNeckShape _shape;
        int _voicing;
        bool _showsPlayer;

        internal Chord Chosen { get; private set; } = new Chord(0, ChordType.Major);
        internal ChordVoicing Voicing => ChordShapes.For(Chosen)[_voicing];
        internal ChordDisplay Display => _display;

        protected override void OnEnter()
        {
            Vector3 facing = Vector3.ProjectOnPlane(Context.Head.forward, Vector3.up);
            if (facing.sqrMagnitude < 0.04f) facing = Vector3.ProjectOnPlane(Context.Head.up, Vector3.up);
            transform.position = Context.Head.position + Quaternion.LookRotation(facing) * panelOffset;
            transform.rotation = Quaternion.LookRotation(transform.position - Context.Head.position);

            // A guitar that has been set up in the fret overlay knows better than what was chosen here.
            if (!Context.Neck.IsLocated && PlayerPrefs.HasKey(LeftHandedKey)) SetLeftHanded(PlayerPrefs.GetInt(LeftHandedKey) == 1);

            for (int i = 0; i < roots.Length; i++)
            {
                int root = i;
                roots[i].onClick.AddListener(() => Choose(new Chord(root, Chosen.Type)));
            }
            for (int i = 0; i < types.Length; i++)
            {
                var type = (ChordType)i;
                types[i].onClick.AddListener(() => Choose(new Chord(Chosen.Root, type)));
            }
            previous.onClick.AddListener(() => Turn(-1));
            next.onClick.AddListener(() => Turn(1));
            whoseHands.onClick.AddListener(() =>
            {
                _showsPlayer = !_showsPlayer;
                Refresh();
            });
            handedness.onClick.AddListener(() =>
            {
                SetLeftHanded(!Context.Neck.Shape.LeftHanded);
                PlayerPrefs.SetInt(LeftHandedKey, Context.Neck.Shape.LeftHanded ? 1 : 0);
                PlayerPrefs.Save();
                Refresh();
            });

            _display = ChordDisplay.Create(transform, handMaterial, neckMaterial);
            Refresh();
            Tick(0f);
        }

        protected override void OnExit()
        {
            Context.Neck.ShowNotes(null);
            if (GiantHandStage.Current != null) GiantHandStage.Current.PlayersHandsHidden = false;
        }

        void SetLeftHanded(bool value)
        {
            GuitarNeckShape shape = Context.Neck.Shape;
            shape.LeftHanded = value;
            Context.Neck.Shape = shape;
        }

        internal void Choose(Chord chord)
        {
            Chosen = chord;
            _voicing = 0;
            // Picking a chord means wanting to see it.
            _showsPlayer = false;
            Refresh();
        }

        void Turn(int by)
        {
            int count = ChordShapes.For(Chosen).Count;
            _voicing = (_voicing + by + count) % count;
            _showsPlayer = false;
            Refresh();
        }

        void Refresh()
        {
            IReadOnlyList<ChordVoicing> voicings = ChordShapes.For(Chosen);
            _shape = Context.Neck.Shape;
            _display.Show(Chosen.Name, Voicing, _shape);
            Context.Neck.ShowNotes(Voicing.Notes);

            for (int i = 0; i < roots.Length; i++) roots[i].image.color = i == Chosen.Root ? On : Off;
            for (int i = 0; i < types.Length; i++) types[i].image.color = i == (int)Chosen.Type ? On : Off;
            previous.interactable = next.interactable = voicings.Count > 1;
            Label(whoseHands, _showsPlayer ? "Show the chord" : "Show my hands");
            Label(handedness, _shape.LeftHanded ? "Left-handed" : "Right-handed");
            details.text = $"{Chosen.Name}\n<size=65%>Notes: {string.Join("  ", Chosen.NoteNames)}\nShape {_voicing + 1} of {voicings.Count}</size>";
            fingering.text = Fingering(Voicing);
        }

        static void Label(Button button, string text) => button.GetComponentInChildren<TMP_Text>(true).text = text;

        /// <summary>The chart that guitarists write, thickest string first, with each fret in its finger's colour.</summary>
        string Fingering(ChordVoicing voicing)
        {
            var frets = new StringBuilder("<mspace=1.15em>");
            foreach (FretNote note in voicing.Notes.Reverse())
            {
                if (note.Muted) frets.Append("<color=#9A9AA4>x</color>");
                else if (note.Finger == null) frets.Append('0');
                // Two digits must share one column.
                else frets.Append($"<color=#{Hex(note.Finger.Value)}>{(note.Fret < 10 ? note.Fret.ToString() : $"</mspace><space=0.1em>{note.Fret}<space=0.1em><mspace=1.15em>")}</color>");
            }
            frets.Append("</mspace>\n<size=50%><color=#B8B8C4>Thickest string first. 0 open, x not played.</color>\n");
            for (var f = Finger.Index; f <= Finger.Little; f++)
                if (voicing.PressedBy(f).Any())
                    frets.Append($"<color=#{Hex(f)}>{f}</color>   ");
            return frets.Append("</size>").ToString();
        }

        string Hex(Finger finger) => ColorUtility.ToHtmlStringRGB(_display.FingerColors[(int)finger]);

        void LateUpdate() => Tick(Time.unscaledDeltaTime);

        internal void Tick(float deltaTime)
        {
            if (_display == null) return;
            GuitarNeckShape shape = Context.Neck.Shape;
            // Another guitar may have been chosen in the fret overlay.
            if (shape.LeftHanded != _shape.LeftHanded || shape.ScaleLength != _shape.ScaleLength || shape.StringSpreadAtNut != _shape.StringSpreadAtNut) Refresh();

            GiantHandStage stage = GiantHandStage.Current;
            bool show = stage != null && stage.IsPlaced && !_showsPlayer;
            if (stage != null) stage.PlayersHandsHidden = show;
            _display.gameObject.SetActive(show);
            if (show) _display.Follow(stage.Pose, stage.Scale, stage.Distance, stage.View, deltaTime);
        }
    }
}
