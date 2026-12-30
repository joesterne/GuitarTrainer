using System.Collections.Generic;
using UnityEngine;

namespace GuitarAR.Hands
{
    /// <summary>
    /// Describes the drawn hand as rounded segments between joints, and builds the skinned mesh.
    /// Each end of a segment is half a sphere on its own bone, and the wall between them is
    /// stretched by the skinning. That means a hand can be posed from joint positions alone, which
    /// keeps mirroring correct and works for hands from any source.
    /// </summary>
    public static class HandModel
    {
        public readonly struct Segment
        {
            public readonly HandJoint From, To;
            public readonly float FromRadius, ToRadius;
            /// <summary>0 to 4 for a finger, 5 for the palm.</summary>
            public readonly int Part;

            public Segment(HandJoint from, HandJoint to, float fromRadius, float toRadius, int part)
            {
                From = from; To = to; FromRadius = fromRadius; ToRadius = toRadius; Part = part;
            }
        }

        public const int PalmPart = 5;
        const int Sides = 12;
        const int RingsPerCap = 4;

        public static readonly IReadOnlyList<Segment> Segments = BuildSegments();

        static List<Segment> BuildSegments()
        {
            var s = new List<Segment>();
            void Add(HandJoint a, HandJoint b, float ra, float rb, int part) => s.Add(new Segment(a, b, ra, rb, part));

            Add(HandJoint.ThumbMetacarpal, HandJoint.ThumbProximal, 0.0135f, 0.0120f, 0);
            Add(HandJoint.ThumbProximal, HandJoint.ThumbDistal, 0.0120f, 0.0105f, 0);
            Add(HandJoint.ThumbDistal, HandJoint.ThumbTip, 0.0105f, 0.0080f, 0);

            float[] size = { 1f, 1f, 0.95f, 0.85f };
            for (int f = 0; f < 4; f++)
            {
                int meta = 6 + f * 5;
                float k = size[f];
                HandJoint J(int i) => (HandJoint)(meta + i);
                Add(J(1), J(2), 0.0105f * k, 0.0095f * k, f + 1);
                Add(J(2), J(3), 0.0095f * k, 0.0085f * k, f + 1);
                Add(J(3), J(4), 0.0085f * k, 0.0068f * k, f + 1);
                Add(HandJoint.Wrist, J(0), 0.0170f, 0.0140f, PalmPart);
                Add(J(0), J(1), 0.0140f, 0.0112f * k, PalmPart);
                if (f < 3)
                {
                    Add(J(1), (HandJoint)(meta + 6), 0.0108f * k, 0.0108f * size[f + 1], PalmPart);
                    Add(J(0), (HandJoint)(meta + 6), 0.0125f, 0.0100f, PalmPart);
                }
            }
            Add(HandJoint.Wrist, HandJoint.ThumbMetacarpal, 0.0170f, 0.0140f, PalmPart);
            Add(HandJoint.ThumbProximal, HandJoint.IndexMetacarpal, 0.0100f, 0.0130f, PalmPart);
            return s;
        }

        /// <summary>
        /// Builds the mesh. Bone 2n and 2n+1 are the two ends of segment n. Each bone's +Z must
        /// point along the segment and its scale must be the radius. UV0.x carries the part number.
        /// </summary>
        public static Mesh BuildMesh()
        {
            var vertices = new List<Vector3>();
            var normals = new List<Vector3>();
            var uv = new List<Vector2>();
            var weights = new List<BoneWeight>();
            var triangles = new List<int>();

            for (int n = 0; n < Segments.Count; n++)
            {
                int first = vertices.Count;
                // Rings run from the tip of the back cap to the tip of the front cap.
                for (int ring = 0; ring < RingsPerCap * 2; ring++)
                {
                    bool front = ring >= RingsPerCap;
                    float latitude = front
                        ? (ring - RingsPerCap) / (RingsPerCap - 1f) * 90f
                        : (ring / (RingsPerCap - 1f) - 1f) * 90f;
                    float z = Mathf.Sin(latitude * Mathf.Deg2Rad);
                    float r = Mathf.Cos(latitude * Mathf.Deg2Rad);
                    for (int side = 0; side < Sides; side++)
                    {
                        float a = side * 2f * Mathf.PI / Sides;
                        var p = new Vector3(Mathf.Cos(a) * r, Mathf.Sin(a) * r, z);
                        vertices.Add(p);
                        normals.Add(p.normalized);
                        uv.Add(new Vector2(Segments[n].Part, 0f));
                        weights.Add(new BoneWeight { boneIndex0 = n * 2 + (front ? 1 : 0), weight0 = 1f });
                    }
                }
                for (int ring = 0; ring < RingsPerCap * 2 - 1; ring++)
                {
                    for (int side = 0; side < Sides; side++)
                    {
                        int a = first + ring * Sides + side;
                        int b = first + ring * Sides + (side + 1) % Sides;
                        int c = a + Sides, d = b + Sides;
                        triangles.Add(a); triangles.Add(b); triangles.Add(c);
                        triangles.Add(b); triangles.Add(d); triangles.Add(c);
                    }
                }
            }

            var bind = new Matrix4x4[Segments.Count * 2];
            for (int i = 0; i < bind.Length; i++) bind[i] = Matrix4x4.identity;

            var mesh = new Mesh { name = "Giant Hand" };
            mesh.SetVertices(vertices);
            mesh.SetNormals(normals);
            mesh.SetUVs(0, uv);
            mesh.SetTriangles(triangles, 0);
            mesh.boneWeights = weights.ToArray();
            mesh.bindposes = bind;
            mesh.bounds = new Bounds(Vector3.zero, Vector3.one * 2f);
            return mesh;
        }
    }
}
