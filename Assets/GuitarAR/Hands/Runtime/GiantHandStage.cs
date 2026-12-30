using UnityEngine;

namespace GuitarAR.Hands
{
    /// <summary>
    /// The core feature: mirrors the player's hands, live, onto large hands across the room.
    /// It sets itself up from where the player's hands are the first time that both are visible.
    /// </summary>
    [DefaultExecutionOrder(300)]
    public sealed class GiantHandStage : MonoBehaviour
    {
        public const float MinScale = 2f, MaxScale = 10f, MinDistance = 1.5f, MaxDistance = 6f;

        [SerializeField] HandTracker hands;
        [SerializeField] Transform head;
        [SerializeField] Material material;
        [SerializeField] GiantHandView view = GiantHandView.Mirror;
        [SerializeField, Range(MinScale, MaxScale)] float scale = 6f;
        [SerializeField, Range(MinDistance, MaxDistance)] float distance = 3f;
        [SerializeField, Tooltip("Height of the middle of the giant hands relative to the player's eyes, in metres.")]
        float heightFromEyes = -0.1f;
        [SerializeField, Tooltip("How long both hands must be visible before the stage sets itself up.")]
        float settleSeconds = 0.75f;

        GiantHand _left, _right;
        Pose _play, _stage;
        Vector3 _eyes;
        float _bothVisibleFor;

        /// <summary>The stage in the scene, for modes that show something of their own there.</summary>
        public static GiantHandStage Current { get; private set; }

        public bool IsPlaced { get; private set; }

        /// <summary>Middle of the giant hands, facing the same way as the player. Only useful once placed.</summary>
        public Pose Pose => _stage;

        /// <summary>Set while something else takes the place of the player's own giant hands. Undo it in OnExit.</summary>
        public bool PlayersHandsHidden { get; set; }

        public GiantHandView View { get => view; set => view = value; }

        public float Scale { get => scale; set => scale = Mathf.Clamp(value, MinScale, MaxScale); }

        public float Distance
        {
            get => distance;
            set
            {
                distance = Mathf.Clamp(value, MinDistance, MaxDistance);
                if (IsPlaced) PlaceStage();
            }
        }

        public void Configure(HandTracker tracker, Transform headTransform, Material handMaterial)
        {
            hands = tracker;
            head = headTransform;
            material = handMaterial;
        }

        /// <summary>Forgets the placement, so that the stage sets up again around the player's hands.</summary>
        public void Recentre()
        {
            IsPlaced = false;
            _bothVisibleFor = 0f;
        }

        void OnEnable() => Current = this;

        void OnDisable()
        {
            if (Current == this) Current = null;
        }

        void LateUpdate() => Tick(Time.unscaledDeltaTime);

        internal void Tick(float deltaTime)
        {
            if (hands == null || head == null) return;
            if (_left == null)
            {
                _left = GiantHand.Create("Giant Left Hand", transform, material);
                _right = GiantHand.Create("Giant Right Hand", transform, material);
            }

            HandFrame left = hands.Get(Side.Left), right = hands.Get(Side.Right);
            if (!IsPlaced)
            {
                _bothVisibleFor = left.IsTracked && right.IsTracked ? _bothVisibleFor + deltaTime : 0f;
                if (_bothVisibleFor < settleSeconds) return;
                PlaceAround((left[HandJoint.Palm].position + right[HandJoint.Palm].position) * 0.5f);
            }

            if (PlayersHandsHidden)
            {
                _left.FadeOut(deltaTime);
                _right.FadeOut(deltaTime);
                return;
            }
            var mapping = new GiantHandMapping(_play, _stage, scale, view);
            _left.Show(left, mapping, deltaTime);
            _right.Show(right, mapping, deltaTime);
        }

        void PlaceAround(Vector3 middleOfHands)
        {
            Vector3 facing = Vector3.ProjectOnPlane(head.forward, Vector3.up);
            // Looking straight down at the guitar leaves no level direction, but the top of the head has one.
            if (facing.sqrMagnitude < 0.04f) facing = Vector3.ProjectOnPlane(head.up, Vector3.up);
            Quaternion rotation = Quaternion.LookRotation(facing.normalized);

            _play = new Pose(middleOfHands, rotation);
            _eyes = head.position;
            PlaceStage();
            IsPlaced = true;
        }

        void PlaceStage()
        {
            Vector3 position = _eyes + _play.rotation * new Vector3(0f, 0f, distance);
            position.y = _eyes.y + heightFromEyes;
            _stage = new Pose(position, _play.rotation);
        }
    }
}
