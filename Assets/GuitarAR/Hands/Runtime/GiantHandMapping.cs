using UnityEngine;

namespace GuitarAR.Hands
{
    public enum GiantHandView
    {
        /// <summary>Like a mirror: the left hand stays on the left and you see your hands from the front.</summary>
        Mirror,
        /// <summary>As if you were standing behind the giant hands, seeing them the way you see your own.</summary>
        SameAsMine
    }

    /// <summary>
    /// Turns a point near the player into a point on the giant hands. Both ends are fixed in the
    /// room, so moving your head never moves the giant hands; only moving your hands does.
    /// </summary>
    public readonly struct GiantHandMapping
    {
        readonly Vector3 _playOrigin;
        readonly Quaternion _toPlay;
        readonly Vector3 _stageOrigin;
        readonly Quaternion _stageRotation;
        readonly float _depthSign;
        readonly float _travel;

        public float Scale { get; }

        /// <summary>
        /// How far the giant hands travel compared with how much they are enlarged. At 1 they are a
        /// true enlargement, which puts them too far apart to see both at once. Each hand's own
        /// shape is never squeezed, only the space between the two hands and their travel.
        /// </summary>
        public const float Travel = 0.5f;

        /// <param name="play">Middle of where the player's hands are, facing the way the player faces.</param>
        /// <param name="stage">Middle of the giant hands, facing the same way as the player.</param>
        /// <param name="travel">Use 1 to keep a hand in place against other things that are enlarged with it.</param>
        public GiantHandMapping(Pose play, Pose stage, float scale, GiantHandView view, float travel = Travel)
        {
            _travel = travel;
            _playOrigin = play.position;
            _toPlay = Quaternion.Inverse(play.rotation);
            _stageOrigin = stage.position;
            _stageRotation = stage.rotation;
            Scale = scale;
            _depthSign = view == GiantHandView.Mirror ? -1f : 1f;
        }

        /// <summary>Maps a point that belongs to a hand whose palm is at <paramref name="palm"/>.</summary>
        public Vector3 Map(Vector3 world, Vector3 palm)
        {
            Vector3 p = _toPlay * ((world - palm) + (palm - _playOrigin) * _travel) * Scale;
            p.z *= _depthSign;
            return _stageOrigin + _stageRotation * p;
        }
    }
}
