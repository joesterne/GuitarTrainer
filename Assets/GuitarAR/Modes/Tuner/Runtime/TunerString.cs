using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace GuitarAR.Modes.Tuner
{
    /// <summary>One string on the panel: its note, and a marker above or below the middle line for too high or too low.</summary>
    public sealed class TunerString : MonoBehaviour
    {
        const float FullScale = 50f;               // Cents from the middle to either end.

        [SerializeField] Button button;
        [SerializeField] Image background, marker;
        [SerializeField] TMP_Text note, number;
        [SerializeField, Tooltip("How far the marker can move from the middle, in canvas units.")] float travel;

        static readonly Color Idle = new Color(0.14f, 0.16f, 0.21f), Active = new Color(0.24f, 0.30f, 0.42f);

        public Button Button => button;

        public void SetNote(string letter) => note.text = letter;

        public void Show(StringTuner.Result result, bool active)
        {
            background.color = active ? Active : Idle;
            marker.enabled = result.Heard;
            float cents = result.InTune ? 0f : result.Cents;
            marker.rectTransform.anchoredPosition = new Vector2(0f, Mathf.Clamp(cents / FullScale, -1f, 1f) * travel);
            marker.color = number.color = TunerMode.ColourOf(result);
            number.text = TunerMode.Offset(result);
        }
    }
}
