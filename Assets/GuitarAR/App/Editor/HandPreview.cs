using System.IO;
using GuitarAR.Hands;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace GuitarAR.App.EditorTools
{
    /// <summary>Renders the giant hands with demo poses to PNG files, to check the drawing without a headset.</summary>
    public static class HandPreview
    {
        [MenuItem("Guitar AR/Render hand previews")]
        public static void Render()
        {
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            var material = AssetDatabase.LoadAssetAtPath<Material>("Assets/GuitarAR/Hands/GiantHand.mat");
            Directory.CreateDirectory("Builds/Previews");

            var camera = new GameObject("Eye").AddComponent<Camera>();
            camera.transform.position = new Vector3(0f, 1.5f, 0f);
            camera.fieldOfView = 66f;
            camera.aspect = 70f / 66f;
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = new Color(0.16f, 0.17f, 0.20f);

            foreach (GiantHandView view in new[] { GiantHandView.Mirror, GiantHandView.SameAsMine })
            {
                var source = new DemoHands(null, () => 2.0);
                var left = new HandFrame(Side.Left);
                var right = new HandFrame(Side.Right);
                source.Read(left);
                source.Read(right);
                right.FingerHighConfidence[(int)Finger.Ring] = false;

                Vector3 middle = (left[HandJoint.Palm].position + right[HandJoint.Palm].position) * 0.5f;
                var mapping = new GiantHandMapping(new Pose(middle, Quaternion.identity),
                    new Pose(new Vector3(0f, 1.4f, 3f), Quaternion.identity), 6f, view);
                GiantHand a = GiantHand.Create("L", null, material), b = GiantHand.Create("R", null, material);
                a.Show(left, mapping, 1f);
                b.Show(right, mapping, 1f);
                Save(camera, $"Builds/Previews/{view}.png");
                Object.DestroyImmediate(a.gameObject);
                Object.DestroyImmediate(b.gameObject);
            }
            Debug.Log("GUITAR_AR_PREVIEW_OK");
        }

        static void Save(Camera camera, string path)
        {
            var target = new RenderTexture(1400, 1320, 24) { antiAliasing = 4 };
            camera.targetTexture = target;
            camera.Render();
            RenderTexture.active = target;
            var image = new Texture2D(target.width, target.height, TextureFormat.RGB24, false);
            image.ReadPixels(new Rect(0, 0, target.width, target.height), 0, 0);
            image.Apply();
            File.WriteAllBytes(path, image.EncodeToPNG());
            RenderTexture.active = null;
            camera.targetTexture = null;
        }
    }
}
