using Oculus.Interaction;
using UnityEngine;

namespace GuitarAR.Modes.SheetMusic
{
    /// <summary>
    /// Moves the box while it is held. The box follows the hand, but always stays level and keeps facing
    /// the player, so the music can be read wherever it is let go. Two hands also resize it.
    /// </summary>
    public sealed class SheetGrab : MonoBehaviour, ITransformer
    {
        public const float SmallestSize = 0.4f, LargestSize = 3f;

        /// <summary>The player's head. Without it, the box keeps the direction it has.</summary>
        public Transform Head { get; set; }

        /// <summary>False once the player has locked the box in place.</summary>
        public bool IsLocked { get; set; }

        public float Size
        {
            get => transform.localScale.x;
            set => transform.localScale = Vector3.one * Mathf.Clamp(value, SmallestSize, LargestSize);
        }

        IGrabbable _grabbable;
        Vector3 _held;
        Vector3 _angles;
        float _startSize, _startSpread;

        public void Initialize(IGrabbable grabbable) => _grabbable = grabbable;

        public void BeginTransform()
        {
            // Where on the box it is held. This stays at the hand, even while the box turns or grows.
            _held = transform.InverseTransformPoint(Middle(out _startSpread));
            _startSize = Size;
            _angles = Angles(transform.forward, transform.eulerAngles.y);
        }

        public void UpdateTransform()
        {
            if (IsLocked || _grabbable.GrabPoints.Count == 0) return;
            Vector3 middle = Middle(out float spread);
            if (_grabbable.GrabPoints.Count > 1 && _startSpread > 0.02f) Size = _startSize * spread / _startSpread;
            transform.position = middle - transform.rotation * (_held * Size);
            if (Head == null) return;
            // Turning each angle by itself keeps the box level on the way, too.
            Vector3 wanted = Angles(transform.position - Head.position, _angles.y);
            float part = 1 - Mathf.Exp(-14 * Time.unscaledDeltaTime);
            _angles = new Vector3(Mathf.LerpAngle(_angles.x, wanted.x, part), Mathf.LerpAngle(_angles.y, wanted.y, part), 0);
            transform.rotation = Quaternion.Euler(_angles);
            transform.position = middle - transform.rotation * (_held * Size);
        }

        public void EndTransform() { }

        /// <summary>The direction in which a box there faces the player, without leaning sideways.</summary>
        public static Quaternion Facing(Vector3 box, Vector3 head) => Quaternion.Euler(Angles(box - head, 0));

        /// <summary>Straight above or below there is no way to face the player, so there it keeps <paramref name="heading"/>.</summary>
        static Vector3 Angles(Vector3 away, float heading)
        {
            float flat = new Vector2(away.x, away.z).magnitude;
            return new Vector3(-Mathf.Atan2(away.y, flat) * Mathf.Rad2Deg, flat < 0.05f ? heading : Mathf.Atan2(away.x, away.z) * Mathf.Rad2Deg, 0);
        }

        Vector3 Middle(out float spread)
        {
            Vector3 sum = Vector3.zero;
            foreach (Pose point in _grabbable.GrabPoints) sum += point.position;
            Vector3 middle = sum / _grabbable.GrabPoints.Count;
            spread = 0;
            foreach (Pose point in _grabbable.GrabPoints) spread += Vector3.Distance(point.position, middle) / _grabbable.GrabPoints.Count;
            return middle;
        }
    }
}
