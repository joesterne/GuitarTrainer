using UnityEngine;

namespace GuitarAR.Modes.Amp
{
    /// <summary>What the amp looks like: which box, how its knobs stand, a lamp, and cones that move with the sound.</summary>
    public sealed class AmpCabinet : MonoBehaviour
    {
        [SerializeField, Tooltip("In the order of Speaker.")] GameObject[] boxes;
        [SerializeField, Tooltip("Six for each box, in the order of Knob.")] Transform[] knobs;
        [SerializeField] Transform[] cones;
        [SerializeField] Renderer[] lamps;
        [SerializeField, Tooltip("The handle, and the whole box.")] BoxCollider handle, body;
        [SerializeField, Tooltip("Width, height and depth of each box, in metres.")] Vector3[] sizes;

        static readonly int ColourId = Shader.PropertyToID("_Color");
        static readonly Color Dim = new Color(0.25f, 0.03f, 0.02f), Bright = new Color(1f, 0.25f, 0.12f);
        MaterialPropertyBlock _lamp;

        public void Show(in AmpSettings settings)
        {
            for (int i = 0; i < boxes.Length; i++) boxes[i].SetActive(i == (int)settings.speaker);
            Vector3 size = sizes[(int)settings.speaker];
            handle.center = new Vector3(0, size.y + 0.03f, 0);
            body.center = new Vector3(0, size.y / 2, 0);
            body.size = size;
            for (int i = 0; i < knobs.Length; i++)
                knobs[i].localRotation = Quaternion.Euler(0, 0, AmpKnob.Angle(settings[(Knob)(i % AmpSettings.Knobs)]));
        }

        /// <summary>Called every frame with how loud the amp is.</summary>
        public void Move(bool on, float loudness)
        {
            _lamp ??= new MaterialPropertyBlock();
            _lamp.SetColor(ColourId, on ? Color.Lerp(Bright * 0.7f, Bright, loudness * 2) : Dim);
            foreach (Renderer lamp in lamps) lamp.SetPropertyBlock(_lamp);
            float push = Mathf.Min(0.008f, loudness * 0.015f) * Mathf.Sin(Time.time * 90);
            foreach (Transform cone in cones)
            {
                Vector3 at = cone.localPosition;
                at.z = push;
                cone.localPosition = at;
            }
        }
    }
}
