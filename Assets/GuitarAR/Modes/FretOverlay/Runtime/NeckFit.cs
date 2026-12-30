using UnityEngine;

namespace GuitarAR.Modes.FretOverlay
{
    /// <summary>
    /// Turns touched points into a neck pose. Works in any frame: the room, or one fixed to the guitar.
    /// </summary>
    public static class NeckFit
    {
        public const int MiddleFret = 12;

        /// <param name="nut">Middle of the nut.</param>
        /// <param name="fret12">Middle of the 12th fret.</param>
        /// <param name="lowerBody">Any point on the front of the body, well below the strings.</param>
        public static Pose FromTouches(GuitarNeckShape shape, Vector3 nut, Vector3 fret12, Vector3 lowerBody)
        {
            Vector3 along = (fret12 - nut).normalized;
            // Below the strings is the thin string's side, which is -X, or +X on a left-handed guitar.
            Vector3 below = Vector3.ProjectOnPlane(lowerBody - nut, along).normalized;
            Vector3 right = shape.LeftHanded ? below : -below;
            return Place(shape, nut, fret12, Vector3.Cross(along, right));
        }

        /// <summary>For realigning: assumes that the fretboard still faces the way it did.</summary>
        public static Pose FromTwoTouches(GuitarNeckShape shape, Vector3 nut, Vector3 fret12, Vector3 previousUp) =>
            Place(shape, nut, fret12, previousUp);

        static Pose Place(GuitarNeckShape shape, Vector3 nut, Vector3 fret12, Vector3 up)
        {
            Quaternion rotation = Quaternion.LookRotation(fret12 - nut, up);
            // The real spacing is known better than fingertips are, so centre it between the two touches.
            Vector3 middle = (nut + fret12) * 0.5f;
            return new Pose(middle - rotation * Vector3.forward * (shape.FretDistance(MiddleFret) * 0.5f), rotation);
        }

        /// <summary>Slides the neck, given in neck directions: across, out of the fretboard, along.</summary>
        public static Pose Slide(Pose neck, Vector3 by) => new Pose(neck.position + neck.rotation * by, neck.rotation);

        /// <summary>Moves the 12th fret across or out of the fretboard, while the nut stays where it is.</summary>
        public static Pose Swing(GuitarNeckShape shape, Pose neck, float across, float outwards)
        {
            float z = shape.FretDistance(MiddleFret);
            Vector3 along = neck.rotation * new Vector3(across, outwards, z);
            return new Pose(neck.position, Quaternion.LookRotation(along, neck.rotation * Vector3.up));
        }

        /// <summary>Turns the fretboard about the line of the neck.</summary>
        public static Pose Roll(Pose neck, float degrees) =>
            new Pose(neck.position, neck.rotation * Quaternion.AngleAxis(degrees, Vector3.forward));
    }

    /// <summary>
    /// Notices when a fingertip has gone to a new place and stayed there, so that nothing has to be
    /// pressed while both hands are on the guitar.
    /// </summary>
    public sealed class TouchDetector
    {
        public const float HoldSeconds = 0.8f, StillRadius = 0.006f, MustMove = 0.08f;

        Vector3 _from, _anchor, _sum;
        int _count;
        float _held;
        bool _hasFrom, _moved;

        /// <summary>From 0 to 1, how much of the hold is done.</summary>
        public float Progress => _moved ? Mathf.Clamp01(_held / HoldSeconds) : 0f;

        public void Begin()
        {
            _hasFrom = _moved = false;
            Restart(Vector3.zero);
        }

        void Restart(Vector3 at)
        {
            _anchor = at;
            _sum = Vector3.zero;
            _count = 0;
            _held = 0f;
        }

        /// <summary>Returns true once, with the average position of the hold.</summary>
        public bool Add(Vector3 tip, float deltaTime, out Vector3 touched)
        {
            touched = default;
            if (!_hasFrom)
            {
                _from = tip;
                _hasFrom = true;
            }
            if (!_moved)
            {
                _moved = Vector3.Distance(tip, _from) > MustMove;
                Restart(tip);
                return false;
            }
            if (Vector3.Distance(tip, _anchor) > StillRadius)
            {
                Restart(tip);
                return false;
            }
            _sum += tip;
            _count++;
            _held += deltaTime;
            if (_held < HoldSeconds) return false;
            touched = _sum / _count;
            Begin();
            return true;
        }

        /// <summary>Call when the fingertip can't be seen well.</summary>
        public void Interrupt() => Restart(_anchor);
    }
}
