using GuitarAR.Hands;
using NUnit.Framework;
using UnityEngine;

namespace GuitarAR.Tests
{
    public class GiantHandTests
    {
        static readonly Pose Play = new Pose(new Vector3(1f, 1f, 2f), Quaternion.Euler(0f, 90f, 0f));
        static readonly Pose Stage = new Pose(new Vector3(5f, 1.5f, 2f), Quaternion.Euler(0f, 90f, 0f));

        // The player faces +X here, so their right is -Z.
        static readonly Vector3 PlayersRight = Vector3.back;

        [TestCase(GiantHandView.Mirror)]
        [TestCase(GiantHandView.SameAsMine)]
        public void LeftStaysLeftAndUpStaysUp(GiantHandView view)
        {
            var map = new GiantHandMapping(Play, Stage, 4f, view);
            Vector3 moved = map.Map(Play.position + PlayersRight * 0.1f + Vector3.up * 0.2f, Play.position) - Stage.position;
            Assert.AreEqual(0.4f, Vector3.Dot(moved, PlayersRight), 1e-4f);
            Assert.AreEqual(0.8f, moved.y, 1e-4f);
        }

        [Test]
        public void OnlyTheMirrorTurnsDepthAround()
        {
            Vector3 forward = Vector3.right;
            Vector3 point = Play.position + forward * 0.1f;
            float mirror = Vector3.Dot(new GiantHandMapping(Play, Stage, 4f, GiantHandView.Mirror).Map(point, Play.position) - Stage.position, forward);
            float same = Vector3.Dot(new GiantHandMapping(Play, Stage, 4f, GiantHandView.SameAsMine).Map(point, Play.position) - Stage.position, forward);
            Assert.AreEqual(-0.4f, mirror, 1e-4f);
            Assert.AreEqual(0.4f, same, 1e-4f);
        }

        [Test]
        public void TravelIsReducedButHandShapeIsNot()
        {
            var map = new GiantHandMapping(Play, Stage, 4f, GiantHandView.SameAsMine);
            Vector3 palm = Play.position + PlayersRight * 0.3f, tip = palm + Vector3.up * 0.1f;
            Assert.AreEqual(0.3f * 4f * GiantHandMapping.Travel, (map.Map(palm, palm) - Stage.position).magnitude, 1e-4f);
            Assert.AreEqual(0.4f, (map.Map(tip, palm) - map.Map(palm, palm)).magnitude, 1e-4f);
        }

        [Test]
        public void MeshIsValidAndFacesOutwards()
        {
            Mesh mesh = HandModel.BuildMesh();
            Assert.AreEqual(HandModel.Segments.Count * 2, mesh.bindposes.Length);
            Vector3[] v = mesh.vertices;
            int[] t = mesh.triangles;
            int inwards = 0;
            for (int i = 0; i < t.Length; i += 3)
            {
                Vector3 a = v[t[i]], b = v[t[i + 1]], c = v[t[i + 2]];
                Vector3 normal = Vector3.Cross(b - a, c - a);
                if (normal.sqrMagnitude > 1e-10f && Vector3.Dot(normal, a + b + c) < 0f) inwards++;
            }
            Assert.AreEqual(0, inwards);
        }

        [Test]
        public void HandFadesOutAfterItIsLost()
        {
            var material = new Material(Shader.Find("Guitar AR/Giant Hand"));
            GiantHand hand = GiantHand.Create("hand", null, material);
            var frame = new HandFrame(Side.Left);
            new DemoHands().Read(frame);
            var map = new GiantHandMapping(Play, Stage, 4f, GiantHandView.Mirror);
            hand.Show(frame, map, 1f);
            Assert.AreEqual(1f, hand.Visibility);
            frame.IsTracked = false;
            hand.Show(frame, map, 0.1f);
            Assert.AreEqual(1f, hand.Visibility, "a brief dropout should not flicker");
            hand.Show(frame, map, 1f);
            Assert.AreEqual(0f, hand.Visibility);
            Object.DestroyImmediate(hand.gameObject);
            Object.DestroyImmediate(material);
        }
    }
}
