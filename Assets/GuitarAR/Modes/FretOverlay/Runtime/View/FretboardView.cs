using System.Collections.Generic;
using UnityEngine;

namespace GuitarAR.Modes.FretOverlay
{
    /// <summary>Draws notes, and fret lines while aligning, on the real neck.</summary>
    [RequireComponent(typeof(MeshFilter), typeof(MeshRenderer))]
    public sealed class FretboardView : MonoBehaviour
    {
        // Neighbouring strings are 7 mm apart at the nut, so solid dots must stay smaller than that.
        const float DotRadius = 0.0065f, Lift = 0.003f, WireWidth = 0.0012f;

        /// <summary>The same finger colours as the giant hands: thumb, index, middle, ring, little.</summary>
        public static readonly Color[] FingerColors =
        {
            new Color(0.96f, 0.77f, 0.36f), new Color(0.98f, 0.47f, 0.38f), new Color(0.42f, 0.80f, 0.52f),
            new Color(0.36f, 0.66f, 0.98f), new Color(0.76f, 0.54f, 0.97f)
        };
        static readonly Color AnyFinger = new Color(1f, 0.92f, 0.55f), Open = new Color(0.9f, 0.95f, 1f), Muted = new Color(1f, 0.35f, 0.35f);

        readonly List<Vector3> _positions = new List<Vector3>();
        readonly List<Color> _colors = new List<Color>();
        readonly List<Vector2> _corners = new List<Vector2>(), _marks = new List<Vector2>();
        readonly List<int> _triangles = new List<int>();
        Mesh _mesh;

        /// <summary>Rebuilds the drawing. Moving the neck afterwards only needs <see cref="Follow"/>.</summary>
        public void Show(GuitarNeckShape shape, IEnumerable<FretNote> notes, bool fretLines)
        {
            _positions.Clear();
            _colors.Clear();
            _corners.Clear();
            _marks.Clear();
            _triangles.Clear();

            if (fretLines)
            {
                for (int fret = 0; fret <= 12; fret++)
                {
                    bool landmark = fret == 0 || fret == 3 || fret == 5 || fret == 7 || fret == 9 || fret == 12;
                    Color color = fret == 0 || fret == 12 ? new Color(1f, 0.85f, 0.3f, 0.95f) : new Color(0.4f, 0.9f, 1f, landmark ? 0.8f : 0.4f);
                    float half = Width(shape, shape.FretDistance(fret)) * 0.5f + 0.003f, z = shape.FretDistance(fret);
                    AddBar(new Vector3(-half, 0f, z), new Vector3(half, 0f, z), color);
                }
                foreach (int side in new[] { -1, 1 })
                {
                    float end = shape.FretDistance(12);
                    AddBar(new Vector3(side * Width(shape, 0f) * 0.5f, 0f, 0f), new Vector3(side * Width(shape, end) * 0.5f, 0f, end),
                        new Color(1f, 1f, 1f, 0.45f));
                }
            }
            if (notes != null)
                foreach (FretNote note in notes)
                {
                    if (note.String < 1 || note.String > shape.StringCount || note.Fret > shape.FretCount) continue;
                    Vector3 at = shape.NotePosition(note.String, note.Muted ? 0 : note.Fret) + Vector3.up * Lift;
                    if (note.Muted) AddMark(at + Vector3.back * 0.008f, 3, Muted);
                    else if (note.Fret <= 0) AddMark(at + Vector3.back * 0.008f, 2, Open);
                    else AddMark(at, 1, note.Finger.HasValue ? FingerColors[(int)note.Finger.Value] : AnyFinger);
                }

            if (_mesh == null)
            {
                _mesh = new Mesh { name = "Fretboard marks", hideFlags = HideFlags.DontSave };
                GetComponent<MeshFilter>().sharedMesh = _mesh;
            }
            _mesh.Clear();
            _mesh.SetVertices(_positions);
            _mesh.SetColors(_colors);
            _mesh.SetUVs(0, _corners);
            _mesh.SetUVs(1, _marks);
            _mesh.SetTriangles(_triangles, 0);
            // The shader grows the dots from single points, so leave room around them.
            Bounds bounds = _mesh.bounds;
            bounds.Expand(0.05f);
            _mesh.bounds = bounds;
        }

        public void Follow(GuitarNeck neck)
        {
            transform.SetPositionAndRotation(neck.Pose.position, neck.Pose.rotation);
            GetComponent<MeshRenderer>().enabled = neck.IsLocated;
        }

        void OnDestroy()
        {
            if (Application.isPlaying) Destroy(_mesh);
            else DestroyImmediate(_mesh);
        }

        static float Width(GuitarNeckShape shape, float z) =>
            Mathf.Lerp(shape.StringSpreadAtNut, shape.StringSpreadAtBridge, z / shape.ScaleLength);

        void AddMark(Vector3 at, int shape, Color color) =>
            AddQuad(at, at, at, at, color, new Vector2(DotRadius, shape));

        /// <summary>Two crossed strips, so that the line shows from the side as well as from the front.</summary>
        void AddBar(Vector3 from, Vector3 to, Color color)
        {
            Vector3 flat = Vector3.Cross(to - from, Vector3.up).normalized * (WireWidth * 0.5f), tall = Vector3.up * WireWidth;
            AddQuad(from - flat, to - flat, to + flat, from + flat, color, Vector2.zero);
            AddQuad(from, to, to + tall, from + tall, color, Vector2.zero);
        }

        void AddQuad(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Color color, Vector2 mark)
        {
            int start = _positions.Count;
            _positions.Add(a);
            _positions.Add(b);
            _positions.Add(c);
            _positions.Add(d);
            _corners.Add(new Vector2(-1f, -1f));
            _corners.Add(new Vector2(1f, -1f));
            _corners.Add(new Vector2(1f, 1f));
            _corners.Add(new Vector2(-1f, 1f));
            for (int i = 0; i < 4; i++)
            {
                _colors.Add(color);
                _marks.Add(mark);
            }
            foreach (int i in new[] { 0, 1, 2, 0, 2, 3 }) _triangles.Add(start + i);
        }
    }
}
