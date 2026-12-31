using GuitarAR.Hands;
using TMPro;
using UnityEngine;

namespace GuitarAR.Modes.Chords
{
    /// <summary>
    /// The giant fretting hand holding a chord on a giant piece of neck. It stands where the player's own
    /// giant hands stand, and follows the same settings for size, distance and view.
    /// </summary>
    internal sealed class ChordDisplay : MonoBehaviour
    {
        /// <summary>
        /// One hand has the whole stage, so it can be larger than the player's own, up to about 40 degrees wide.
        /// That fits the narrower view of VR Glasses, with room to look around.
        /// </summary>
        const float Enlarge = 1.8f, MostWidthPerDistance = 0.72f;

        /// <summary>Width of the picture at life size, in metres.</summary>
        public const float LifeWidth = 0.19f;

        const float ChangeSeconds = 0.7f, Lift = 0.35f;

        static readonly string[] ColorNames = { "_ThumbColor", "_IndexColor", "_MiddleColor", "_RingColor", "_LittleColor" };

        readonly HandAngles _now = new HandAngles();
        readonly HandFrame _hand = new HandFrame(Side.Left);
        readonly TMP_Text[] _frets = new TMP_Text[NeckMesh.FretsShown];
        HandAngles _from, _to;
        GiantHand _giant;
        Transform _enlarged, _neck;
        Mesh _mesh;
        TMP_Text _title;
        GuitarNeckShape _shape;
        Color[] _colors;
        float _progress = 1f, _middle, _middleFrom, _middleTo;
        int _first;

        /// <summary>Indexed by <see cref="Finger"/>.</summary>
        public Color[] FingerColors => _colors;
        internal HandFrame Hand => _hand;

        public static ChordDisplay Create(Transform parent, Material handMaterial, Material neckMaterial)
        {
            var display = new GameObject("Giant chord").AddComponent<ChordDisplay>();
            display.transform.SetParent(parent, false);
            display._colors = System.Array.ConvertAll(ColorNames, handMaterial.GetColor);
            display._giant = GiantHand.Create("Giant Chord Hand", display.transform, handMaterial);

            var neck = new GameObject("Giant neck", typeof(MeshFilter), typeof(MeshRenderer));
            // Only the neck may sit under this: the hand and the text don't work inside a mirrored object.
            display._enlarged = new GameObject("Enlarged").transform;
            display._enlarged.SetParent(display.transform, false);
            neck.transform.SetParent(display._enlarged, false);
            neck.GetComponent<MeshRenderer>().sharedMaterial = neckMaterial;
            display._mesh = new Mesh { name = "Giant neck" };
            neck.GetComponent<MeshFilter>().sharedMesh = display._mesh;
            display._neck = neck.transform;

            display._title = display.Label("Chord name", 0.016f);
            for (int i = 0; i < display._frets.Length; i++) display._frets[i] = display.Label("Fret number", 0.009f);
            return display;
        }

        /// <param name="height">Of a line of text, in metres at life size.</param>
        TMP_Text Label(string name, float height)
        {
            var text = new GameObject(name).AddComponent<TextMeshPro>();
            text.transform.SetParent(transform, false);
            text.rectTransform.sizeDelta = new Vector2(0.18f, height * 1.4f);
            text.fontSize = height * 10f;
            text.alignment = TextAlignmentOptions.Center;
            text.textWrappingMode = TextWrappingModes.NoWrap;
            return text;
        }

        void OnDestroy()
        {
            if (_mesh == null) return;
            if (Application.isPlaying) Destroy(_mesh);
            else DestroyImmediate(_mesh);
        }

        public void Show(string title, ChordVoicing voicing, GuitarNeckShape shape)
        {
            HandAngles solved = ChordHandSolver.Solve(shape, voicing);
            _first = NeckMesh.FirstFret(voicing);
            float middle = (shape.FretDistance(_first) + shape.FretDistance(_first + NeckMesh.FretsShown)) * 0.5f;
            bool start = _to == null;
            _from = new HandAngles();
            _from.Blend(start ? solved : _now, start ? solved : _now, 0f);
            _middleFrom = start ? middle : _middle;
            _to = solved;
            _middleTo = middle;
            _progress = start ? 1f : 0f;
            _shape = shape;
            _title.text = title;
            NeckMesh.Fill(_mesh, shape, voicing, _colors);
            for (int i = 0; i < _frets.Length; i++) _frets[i].text = (_first + i + 1).ToString();
        }

        /// <summary>Moves to where the giant hands stand now, and moves the fingers along.</summary>
        public void Follow(Pose stage, float stageScale, float distance, GiantHandView view, float deltaTime)
        {
            if (_to == null) return;
            _progress = Mathf.MoveTowards(_progress, 1f, deltaTime / ChangeSeconds);
            float eased = Mathf.SmoothStep(0f, 1f, _progress);
            _now.Blend(_from, _to, eased);
            _middle = Mathf.Lerp(_middleFrom, _middleTo, eased);
            // Fingers leave the strings on the way to the next chord.
            float lift = Lift * Mathf.Sin(Mathf.PI * eased);
            for (var f = Finger.Index; f <= Finger.Little; f++) _now.Values[HandAngles.IndexOf(f, HandAngles.Bend)] -= lift;

            _now.Pose(_hand);
            for (var f = Finger.Index; f <= Finger.Little; f++) _now.Values[HandAngles.IndexOf(f, HandAngles.Bend)] += lift;
            _hand.Side = Side.Left;
            if (_shape.LeftHanded) HandAngles.Reflect(_hand);

            // Life-size picture around the origin, for someone who looks along +Z. In a mirror the fretboard
            // faces the player. From the player's own side it has to lean back, or the neck would hide the fingers.
            bool mirror = view == GiantHandView.Mirror;
            Vector3 along = _shape.LeftHanded ? Vector3.left : Vector3.right;
            Quaternion turn = Quaternion.LookRotation(along, mirror ? Vector3.forward : new Vector3(0f, 0.8f, -0.6f));
            // The hand reaches further below the neck than above it.
            Vector3 centre = new Vector3(_shape.LeftHanded ? 0.024f : -0.024f, 0f, _middle);
            for (int i = 0; i < HandJoints.Count; i++)
            {
                Pose p = _hand.Joints[i];
                _hand.Joints[i] = new Pose(turn * (p.position - centre), turn * p.rotation);
            }
            _hand.IsTracked = _hand.IsHighConfidence = true;
            for (int f = 0; f < HandJoints.FingerCount; f++) _hand.FingerHighConfidence[f] = true;

            float scale = Mathf.Min(stageScale * Enlarge, distance * MostWidthPerDistance / LifeWidth);
            var mapping = new GiantHandMapping(Pose.identity, stage, scale, view, 1f);
            _giant.Show(_hand, mapping, deltaTime);

            _enlarged.SetPositionAndRotation(stage.position, stage.rotation);
            _enlarged.localScale = new Vector3(scale, scale, mirror ? -scale : scale);
            _neck.localPosition = turn * -centre;
            _neck.localRotation = turn;
            _neck.localScale = new Vector3(_shape.LeftHanded ? -1f : 1f, 1f, 1f);

            Place(_title, new Vector3(0f, 0.078f, 0f), stage, mapping);
            // In the mirror the thumb shows over the edge of the neck, so the numbers stand above it.
            float gap = mirror ? 0.017f : 0.008f;
            float side = _shape.LeftHanded ? -1f : 1f;
            for (int i = 0; i < _frets.Length; i++)
            {
                float z = (_shape.FretDistance(_first + i) + _shape.FretDistance(_first + i + 1)) * 0.5f;
                Vector3 at = new Vector3(side * (NeckMesh.HalfWidth(_shape, z) + gap), 0f, z);
                Place(_frets[i], turn * (at - centre), stage, mapping);
            }
        }

        /// <summary>Text must not be mirrored along with the rest, so it is placed by itself.</summary>
        void Place(TMP_Text text, Vector3 at, Pose stage, in GiantHandMapping mapping)
        {
            text.transform.SetPositionAndRotation(mapping.Map(at, Vector3.zero), stage.rotation);
            text.transform.localScale = Vector3.one * mapping.Scale;
        }
    }
}
