using UnityEngine;

namespace GuitarAR.Hands
{
    /// <summary>Draws one enlarged hand from a <see cref="HandFrame"/>.</summary>
    public sealed class GiantHand : MonoBehaviour
    {
        const float FadeInSeconds = 0.12f;
        const float HoldSeconds = 0.35f;
        const float FadeOutSeconds = 0.5f;

        static readonly int VisibilityId = Shader.PropertyToID("_Visibility");
        static readonly int ConfidenceId = Shader.PropertyToID("_FingerConfidence");
        static readonly int ThumbConfidenceId = Shader.PropertyToID("_ThumbConfidence");
        static Mesh _mesh;

        readonly float[] _confidence = new float[HandJoints.FingerCount];
        readonly Vector3[] _mapped = new Vector3[HandJoints.Count];
        Transform[] _bones;
        SkinnedMeshRenderer _renderer;
        MaterialPropertyBlock _block;
        float _visibility;
        float _lostFor = float.MaxValue;

        public float Visibility => _visibility;

        public static GiantHand Create(string name, Transform parent, Material material)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            var hand = go.AddComponent<GiantHand>();
            hand.Build(material);
            return hand;
        }

        void Build(Material material)
        {
            if (_mesh == null) _mesh = HandModel.BuildMesh();
            _bones = new Transform[HandModel.Segments.Count * 2];
            for (int i = 0; i < _bones.Length; i++)
            {
                _bones[i] = new GameObject("Bone " + i).transform;
                _bones[i].SetParent(transform, false);
            }
            _renderer = gameObject.AddComponent<SkinnedMeshRenderer>();
            _renderer.sharedMesh = _mesh;
            _renderer.bones = _bones;
            _renderer.sharedMaterial = material;
            _renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            _renderer.receiveShadows = false;
            _renderer.lightProbeUsage = UnityEngine.Rendering.LightProbeUsage.Off;
            _renderer.reflectionProbeUsage = UnityEngine.Rendering.ReflectionProbeUsage.Off;
            _renderer.enabled = false;
            _block = new MaterialPropertyBlock();
        }

        public void Show(HandFrame frame, in GiantHandMapping mapping, float deltaTime)
        {
            _lostFor = frame.IsTracked ? 0f : _lostFor + deltaTime;
            bool wanted = _lostFor <= HoldSeconds;
            _visibility = Mathf.MoveTowards(_visibility, wanted ? 1f : 0f, deltaTime / (wanted ? FadeInSeconds : FadeOutSeconds));
            _renderer.enabled = _visibility > 0f;
            if (!_renderer.enabled) return;

            for (int f = 0; f < _confidence.Length; f++)
            {
                float target = frame.IsTracked && frame.FingerHighConfidence[f] ? 1f : 0f;
                _confidence[f] = Mathf.MoveTowards(_confidence[f], target, deltaTime / 0.2f);
            }

            Vector3 palm = frame[HandJoint.Palm].position;
            for (int i = 0; i < HandJoints.Count; i++) _mapped[i] = mapping.Map(frame.Joints[i].position, palm);

            var bounds = new Bounds(_mapped[0], Vector3.zero);
            for (int n = 0; n < HandModel.Segments.Count; n++)
            {
                HandModel.Segment s = HandModel.Segments[n];
                Vector3 a = _mapped[(int)s.From], b = _mapped[(int)s.To];
                Vector3 along = b - a;
                Quaternion rotation = along.sqrMagnitude > 1e-10f ? Quaternion.LookRotation(along) : Quaternion.identity;
                Place(_bones[n * 2], a, rotation, s.FromRadius * mapping.Scale);
                Place(_bones[n * 2 + 1], b, rotation, s.ToRadius * mapping.Scale);
                bounds.Encapsulate(a);
                bounds.Encapsulate(b);
            }
            bounds.Expand(0.05f * mapping.Scale);
            _renderer.bounds = bounds;

            _block.SetFloat(VisibilityId, _visibility);
            _block.SetFloat(ThumbConfidenceId, _confidence[0]);
            _block.SetVector(ConfidenceId, new Vector4(_confidence[1], _confidence[2], _confidence[3], _confidence[4]));
            _renderer.SetPropertyBlock(_block);
        }

        /// <summary>Fades out where it is, at once. Call every frame in place of <see cref="Show"/>.</summary>
        public void FadeOut(float deltaTime)
        {
            _lostFor = float.MaxValue;
            _visibility = Mathf.MoveTowards(_visibility, 0f, deltaTime / FadeOutSeconds);
            _renderer.enabled = _visibility > 0f;
            _block.SetFloat(VisibilityId, _visibility);
            _renderer.SetPropertyBlock(_block);
        }

        static void Place(Transform bone, Vector3 position, Quaternion rotation, float radius)
        {
            bone.SetPositionAndRotation(position, rotation);
            bone.localScale = Vector3.one * radius;
        }
    }
}
