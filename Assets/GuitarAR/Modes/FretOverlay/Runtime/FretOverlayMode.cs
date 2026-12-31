using System;
using System.Collections.Generic;
using TMPro;
using Unity.Collections;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.UI;

namespace GuitarAR.Modes.FretOverlay
{
    /// <summary>
    /// Finds the real guitar neck, publishes it for every mode, and draws notes on its frets.
    ///
    /// With printed stickers on the guitar, the neck is followed as it moves and set up only once.
    /// Without them, the player touches three places and the overlay stays where the guitar was then.
    /// </summary>
    public sealed class FretOverlayMode : PracticeMode
    {
        internal enum Step { Choose, LookAtStickers, TouchNut, TouchFret12, TouchBody, Align, Play }

        enum Part { WholeNeck, FarEnd, Tilt }

        static readonly (string name, float metres)[] ScaleLengths =
        {
            ("25.5 in (Strat, most acoustics)", 0.648f), ("24.75 in (Les Paul)", 0.628f), ("25 in (PRS)", 0.635f),
            ("25.6 in (classical)", 0.650f), ("22.7 in (3/4 size)", 0.577f)
        };

        const float SingleStickerWait = 5f;

        [SerializeField] TMP_Text text;
        [SerializeField] Button[] buttons;
        [SerializeField] Material markMaterial;
        [SerializeField, Tooltip("Where the panel sits relative to the player's head: beside the strumming arm, clear of the guitar.")]
        Vector3 panelOffset = new Vector3(0.30f, -0.08f, 0.52f);

        readonly GuitarTracker _tracker = new GuitarTracker();
        readonly TouchDetector _touch = new TouchDetector();
        readonly List<(string label, Action press)> _choices = new List<(string, Action)>();
        IStickerSource _camera;
        LayoutLearner _learner;
        NeckSetup _setup;
        FretboardView _view;
        bool _useStickers, _twoTouchesOnly;
        Pose _neck = Pose.identity;     // In the room, or relative to the guitar's frame when using stickers
        Vector3 _nut, _fret12;
        string _hint = "";
        float _onlyOneFor;
        Part _part;
        int _stepMillimetres = 2;
        int _chord;
        GuitarStyle _style = GuitarStyle.All[0];

        internal Step Now { get; private set; }
        internal IStickerSource StickerSource { get => _camera; set => _camera = value; }
        internal string SetupPath { get; set; } = null;
        internal string PanelText => text.text;

        GuitarNeckShape Shape => Context.Neck.Shape;
        bool FrameKnown => !_useStickers || _tracker.IsTracking;
        Pose Frame => _useStickers ? _tracker.PoseAt(_camera.Now).ToPose() : Pose.identity;

        protected override void OnEnter()
        {
            Vector3 facing = Vector3.ProjectOnPlane(Context.Head.forward, Vector3.up);
            if (facing.sqrMagnitude < 0.04f) facing = Vector3.ProjectOnPlane(Context.Head.up, Vector3.up);
            Vector3 place = Context.Head.position + Quaternion.LookRotation(facing) * panelOffset;
            transform.SetPositionAndRotation(place, Quaternion.LookRotation(place - Context.Head.position));

            var marks = new GameObject("Marks on the neck", typeof(MeshFilter), typeof(MeshRenderer));
            marks.transform.SetParent(transform, false);
            marks.GetComponent<MeshRenderer>().sharedMaterial = markMaterial;
            _view = marks.AddComponent<FretboardView>();

            _camera ??= gameObject.AddComponent<StickerCamera>();
            _camera.Searched += OnSearched;
            _camera.WhereToLook = (time, view, areas) =>
            {
                if (Now != Step.LookAtStickers) _tracker.LikelyAreas(time, view, areas);
            };
            Context.Neck.NotesChanged += Redraw;

            SetupPath ??= NeckSetup.DefaultPath;
            _setup = NeckSetup.Load(SetupPath);
            _style = GuitarStyle.Get((int)_setup.Style);
            GuitarNeckShape shape = _style.Neck(_setup.LeftHanded);
            shape.ScaleLength = _setup.ScaleLength;
            Context.Neck.Shape = shape;

            if (_setup.Stickers.Length > 0) UseSavedStickers();
            else Go(Step.Choose);
        }

        protected override void OnExit()
        {
            Context.Neck.NotesChanged -= Redraw;
            _camera.Searched -= OnSearched;
            _camera.WhereToLook = null;
            _camera.End();
            // Nothing follows the guitar any more, so other modes must not trust the last position.
            Context.Neck.MarkLost();
        }

        void UseSavedStickers()
        {
            _useStickers = true;
            _neck = Pose.identity;
            _tracker.SetLayout(_setup.ToLayout(), PivotOn(_neck));
            _camera.Begin();
            Go(Step.Play);
        }

        double3 PivotOn(Pose neck) => (float3)(neck.position + neck.rotation * Vector3.forward * Shape.FretDistance(7));

        void OnSearched(double time, CameraView view, NativeArray<StickerSighting> seen)
        {
            if (Now == Step.LookAtStickers) _learner.Add(view, seen);
            else if (_useStickers) _tracker.Update(time, view, seen);
        }

        void LateUpdate() => Tick(Time.unscaledDeltaTime);

        internal void Tick(float deltaTime)
        {
            if (_view == null) return;

            _tracker.Expire(_camera.Now);

            if (Now == Step.LookAtStickers) LookAtStickers(deltaTime);
            else if (Now is Step.TouchNut or Step.TouchFret12 or Step.TouchBody) Touch(deltaTime);

            if (Now is Step.Align or Step.Play && FrameKnown)
            {
                Pose frame = Frame;
                Context.Neck.Publish(new Pose(frame.position + frame.rotation * _neck.position, frame.rotation * _neck.rotation));
            }
            else
            {
                Context.Neck.MarkLost();
            }
            _view.Follow(Context.Neck);
            text.text = Describe();
        }

        void LookAtStickers(float deltaTime)
        {
            _onlyOneFor = _learner.StickersSeen == 1 ? _onlyOneFor + deltaTime : 0f;
            if (!_learner.Ready && _onlyOneFor < SingleStickerWait) return;
            StickerLayout layout = _learner.Solve(out double pixelError);
            if (pixelError > 2)
            {
                // A sticker is loose, or something else in view looks like one.
                _hint = "The stickers seemed to move against each other. Check that they are stuck down flat.";
                _learner = new LayoutLearner();
                return;
            }
            _tracker.SetLayout(layout, 0);
            Go(Step.TouchNut);
        }

        void Touch(float deltaTime)
        {
            HandFrame hand = Context.Hands.Get(Shape.LeftHanded ? Side.Left : Side.Right);
            if (!hand.IsTracked || !FrameKnown)
            {
                _touch.Interrupt();
                return;
            }
            // Measured relative to the stickers, a guitar that shifts between touches does no harm.
            Pose frame = Frame;
            Vector3 tip = Quaternion.Inverse(frame.rotation) * (hand.Tip(Finger.Index).position - frame.position);
            if (!_touch.Add(tip, deltaTime, out Vector3 at)) return;

            if (Now == Step.TouchNut)
            {
                _nut = at;
                Go(Step.TouchFret12);
                return;
            }
            if (Now == Step.TouchFret12)
            {
                float apart = Vector3.Distance(at, _nut);
                if (apart < 0.24f || apart > 0.40f)
                {
                    _hint = $"That was {apart * 100f:0} cm from the nut, which can't be fret 12. Try again.";
                    return;
                }
                _fret12 = at;
                if (!_twoTouchesOnly)
                {
                    Go(Step.TouchBody);
                    return;
                }
                _neck = NeckFit.FromTwoTouches(Shape, _nut, _fret12, _neck.rotation * Vector3.up);
                Go(Step.Align);
                return;
            }

            Vector3 along = (_fret12 - _nut).normalized;
            float aside = Vector3.ProjectOnPlane(at - _nut, along).magnitude;
            if (aside < 0.06f || aside > 0.35f)
            {
                _hint = "Touch the front of the body, further below the strings.";
                return;
            }
            _neck = NeckFit.FromTouches(Shape, _nut, _fret12, at);
            Go(Step.Align);
        }

        void Go(Step step)
        {
            Now = step;
#if UNITY_EDITOR
            if (_demoGuitar != null && step is not (Step.Play or Step.Align))
                VirtualGuitar.Remove(_demoGuitar);
#endif
            _hint = "";
            _choices.Clear();
            switch (step)
            {
                case Step.Choose:
                    _choices.Add(("With stickers", () =>
                    {
                        _useStickers = true;
                        _twoTouchesOnly = false;
                        _learner = new LayoutLearner();
                        _onlyOneFor = 0f;
                        _camera.Begin();
                        Go(Step.LookAtStickers);
                    }));
                    _choices.Add(("Without stickers", () =>
                    {
                        _useStickers = _twoTouchesOnly = false;
                        _camera.End();
                        Go(Step.TouchNut);
                    }));
                    _choices.Add((Shape.LeftHanded ? "Guitar: left-handed" : "Guitar: right-handed", () =>
                    {
                        GuitarNeckShape shape = Shape;
                        shape.LeftHanded = !shape.LeftHanded;
                        Context.Neck.Shape = shape;
                        Go(Step.Choose);
                    }));
                    _choices.Add(("Style: " + _style.Name, NextStyle));
#if UNITY_EDITOR
                    if (Application.isPlaying && !OVRManager.isHmdPresent) _choices.Add(("Demo neck (editor only)", UseDemoNeck));
#endif
                    break;
                case Step.LookAtStickers:
                    _choices.Add(("Back", StartOver));
                    break;
                case Step.TouchNut:
                case Step.TouchFret12:
                case Step.TouchBody:
                    _touch.Begin();
                    _choices.Add(("Back", StartOver));
                    break;
                case Step.Align:
                    AddAlignChoices();
                    break;
                case Step.Play:
                    _choices.Add(("Previous chord", () => ChangeChord(-1)));
                    _choices.Add(("Next chord", () => ChangeChord(1)));
                    _choices.Add(("Realign", Realign));
                    _choices.Add(("Style: " + _style.Name, NextStyle));
                    _choices.Add(("Set up again", StartOver));
                    break;
            }
            for (int i = 0; i < buttons.Length; i++)
            {
                bool used = i < _choices.Count;
                buttons[i].gameObject.SetActive(used);
                buttons[i].onClick.RemoveAllListeners();
                if (!used) continue;
                (string label, Action press) = _choices[i];
                buttons[i].GetComponentInChildren<TMP_Text>(true).text = label;
                buttons[i].onClick.AddListener(() => press());
            }
            Redraw();
        }

        internal void Press(string label)
        {
            foreach ((string name, Action press) in _choices)
                if (name.StartsWith(label, StringComparison.Ordinal))
                {
                    press();
                    return;
                }
            throw new ArgumentException($"There is no button \"{label}\" at step {Now}");
        }

        void StartOver()
        {
            _camera.End();
            _tracker.Reset();
            Go(Step.Choose);
        }

        void Realign()
        {
            if (_useStickers)
            {
                Go(Step.Align);
                return;
            }
            // The guitar has moved, but most likely still faces the same way, so two touches are enough.
            _twoTouchesOnly = true;
            Go(Step.TouchNut);
        }

        void AddAlignChoices()
        {
            float up = Shape.LeftHanded ? -1f : 1f;
            string part = _part == Part.WholeNeck ? "whole neck" : _part == Part.FarEnd ? "12th fret end" : "tilt";
            _choices.Add(("Moving: " + part, () => { _part = (Part)(((int)_part + 1) % 3); Go(Step.Align); }));
            _choices.Add(($"Step: {_stepMillimetres} mm", () => { _stepMillimetres = _stepMillimetres == 1 ? 5 : _stepMillimetres == 5 ? 2 : 1; Go(Step.Align); }));
            if (_part == Part.Tilt)
            {
                _choices.Add(("Top edge towards me", () => Nudge(Vector3.zero, -up)));
                _choices.Add(("Top edge away", () => Nudge(Vector3.zero, up)));
            }
            else
            {
                _choices.Add(("Up", () => Nudge(new Vector3(up, 0f, 0f), 0f)));
                _choices.Add(("Down", () => Nudge(new Vector3(-up, 0f, 0f), 0f)));
                _choices.Add(("Towards me", () => Nudge(Vector3.down, 0f)));
                _choices.Add(("Away from me", () => Nudge(Vector3.up, 0f)));
                if (_part == Part.WholeNeck)
                {
                    _choices.Add(("Towards headstock", () => Nudge(Vector3.back, 0f)));
                    _choices.Add(("Towards body", () => Nudge(Vector3.forward, 0f)));
                }
            }
            _choices.Add(("Length: " + LengthName(), NextLength));
            _choices.Add(("Looks right", FinishAligning));
        }

        void Nudge(Vector3 direction, float tilt)
        {
            Vector3 by = direction * (_stepMillimetres * 0.001f);
            if (_part == Part.WholeNeck) _neck = NeckFit.Slide(_neck, by);
            else if (_part == Part.FarEnd) _neck = NeckFit.Swing(Shape, _neck, by.x, by.y);
            else _neck = NeckFit.Roll(_neck, tilt * _stepMillimetres);
        }

        int LengthIndex()
        {
            int best = 0;
            for (int i = 1; i < ScaleLengths.Length; i++)
                if (Mathf.Abs(ScaleLengths[i].metres - Shape.ScaleLength) < Mathf.Abs(ScaleLengths[best].metres - Shape.ScaleLength)) best = i;
            return best;
        }

        string LengthName() => ScaleLengths[LengthIndex()].name;

        void NextLength()
        {
            GuitarNeckShape shape = Shape;
            shape.ScaleLength = ScaleLengths[(LengthIndex() + 1) % ScaleLengths.Length].metres;
            Context.Neck.Shape = shape;
            Go(Step.Align);
        }

        /// <summary>Changes the neck's width, length and fret count to what is usual for the next type of guitar.</summary>
        void NextStyle()
        {
            _style = GuitarStyle.Get((int)_style.Kind + 1);
            Context.Neck.Shape = _style.Neck(Shape.LeftHanded);
            if (Now == Step.Play) SaveGuitar();
#if UNITY_EDITOR
            if (_demoGuitar != null) DrawDemoGuitar();
#endif
            Go(Now);
        }

        void SaveGuitar()
        {
            _setup.Style = _style.Kind;
            _setup.LeftHanded = Shape.LeftHanded;
            _setup.ScaleLength = Shape.ScaleLength;
            _setup.Save(SetupPath);
        }

        void FinishAligning()
        {
            if (_useStickers)
            {
                // From here on the layout is relative to the neck itself, which is also how it is saved.
                StickerLayout layout = _tracker.Layout;
                layout.ChangeFrame(new Rigid(_neck));
                _neck = Pose.identity;
                _tracker.SetLayout(layout, PivotOn(_neck));
                _setup.SetStickers(layout);
            }
            SaveGuitar();
            Go(Step.Play);
        }

        void ChangeChord(int by)
        {
            int count = ChordShape.Beginner.Count;
            _chord = (_chord + by + count) % count;
            Redraw();
        }

        void Redraw()
        {
            if (_view == null) return;
            IReadOnlyList<FretNote> notes = Now == Step.Play ? Context.Neck.Notes ?? ChordShape.Beginner[_chord].Notes : null;
            _view.Show(Shape, notes, Now == Step.Align);
        }

        string Describe()
        {
            string hint = _hint.Length > 0 ? $"\n<color=#FFD070>{_hint}</color>" : "";
            string pointing = Shape.LeftHanded ? "left" : "right";
            string hold = _touch.Progress > 0f ? $"\nHold still: {_touch.Progress:P0}" : "";
            if (_useStickers && Now != Step.Choose)
            {
                string problem = CameraProblem();
                if (problem != null) return problem;
                if (Now != Step.LookAtStickers && !_tracker.IsTracking)
                    return "Can't see the stickers\n<size=75%>Look towards the guitar, and check that nothing covers them.</size>";
            }
            switch (Now)
            {
                case Step.Choose:
                    return "Show notes on your guitar\n<size=75%>Printed stickers let the notes follow your guitar as it moves. " +
                           "Without them, hold the guitar still and realign when it shifts.</size>";
                case Step.LookAtStickers:
                    return _learner.StickersSeen == 0
                        ? "Look at the stickers on your guitar" + hint
                        : _learner.StickersSeen == 1
                            ? "Found 1 sticker\n<size=75%>If there are more, bring them all into view.</size>" + hint
                            : $"Found {_learner.StickersSeen} stickers\n<size=75%>Move your head slowly from side to side: " +
                              $"{Mathf.Min(100, 100 * _learner.Views / LayoutLearner.ViewsWanted)}%</size>" + hint;
                case Step.TouchNut:
                    return $"Touch the middle of the nut\n<size=75%>That is the strip where the strings leave the headstock. " +
                           $"Use your {pointing} index finger and hold it there.</size>{hold}{hint}";
                case Step.TouchFret12:
                    return $"Touch the middle of the 12th fret wire\n<size=75%>It is usually marked with two dots, just before the wire.</size>{hold}{hint}";
                case Step.TouchBody:
                    return $"Touch the front of the body, well below the strings\n<size=75%>Near the knobs on an electric guitar.</size>{hold}{hint}";
                case Step.Align:
                    return "Line up the drawn frets with the real ones\n<size=75%>The yellow lines are the nut and fret 12.</size>";
                default:
                    if (Context.Neck.Notes != null) return "Showing notes on your guitar";
                    return $"{ChordShape.Beginner[_chord].Name}\n<size=75%>{FingerKey()}</size>";
            }
        }

        string CameraProblem() => _camera.State switch
        {
            StickerCameraState.Asking => "Allow camera access to follow the stickers\n<size=75%>Pictures stay on the headset and are not saved.</size>",
            StickerCameraState.Refused => "No camera access\n<size=75%>Allow it in the headset's app permissions, or set up again without stickers.</size>",
            StickerCameraState.Unavailable => "The headset's camera isn't available\n<size=75%>Set up again without stickers.</size>",
            StickerCameraState.Starting => "Starting the camera",
            _ => null
        };

        static string FingerKey()
        {
            var parts = new List<string>();
            for (int f = 1; f < 5; f++)
                parts.Add($"<color=#{ColorUtility.ToHtmlStringRGB(FretboardView.FingerColors[f])}>{((Finger)f).ToString().ToLowerInvariant()}</color>");
            return string.Join("  ", parts);
        }

#if UNITY_EDITOR
        GameObject _demoGuitar;

        /// <summary>Puts a drawn guitar where the editor's made-up guitarist holds one.</summary>
        internal void UseDemoNeck()
        {
            _useStickers = false;
            _twoTouchesOnly = false;
            _neck = new Pose(new Vector3(-0.52f, 1.22f, 0.36f), Quaternion.LookRotation(new Vector3(1f, -0.28f, 0f), new Vector3(0f, 0.2f, 1f)));
            Go(Step.Play);
            DrawDemoGuitar();
        }

        void DrawDemoGuitar()
        {
            VirtualGuitar.Remove(_demoGuitar);
            _demoGuitar = VirtualGuitar.Create(_style.Kind, Shape, _view.transform);
        }
#endif
    }
}
