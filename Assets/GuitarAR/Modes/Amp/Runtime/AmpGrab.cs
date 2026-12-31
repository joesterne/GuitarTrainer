using Oculus.Interaction;
using UnityEngine;

namespace GuitarAR.Modes.Amp
{
    /// <summary>Moves the amp while it is held. It stays upright and keeps its front to the player.</summary>
    public sealed class AmpGrab : MonoBehaviour, ITransformer
    {
        public Transform Head { get; set; }

        IGrabbable _grabbable;
        Vector3 _held;

        public void Initialize(IGrabbable grabbable) => _grabbable = grabbable;

        public void BeginTransform() => _held = Quaternion.Inverse(transform.rotation) * (_grabbable.GrabPoints[0].position - transform.position);

        public void UpdateTransform()
        {
            if (_grabbable.GrabPoints.Count == 0) return;
            Vector3 hand = _grabbable.GrabPoints[0].position;
            if (Head != null) transform.rotation = Facing(hand, Head.position, transform.rotation);
            transform.position = hand - transform.rotation * _held;
        }

        public void EndTransform() { }

        /// <summary>The front is the side towards negative z, like every panel in the app.</summary>
        public static Quaternion Facing(Vector3 amp, Vector3 head, Quaternion otherwise)
        {
            Vector3 away = Vector3.ProjectOnPlane(amp - head, Vector3.up);
            return away.sqrMagnitude < 0.01f ? otherwise : Quaternion.LookRotation(away);
        }
    }
}
