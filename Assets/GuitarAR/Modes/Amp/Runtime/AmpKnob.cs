using System;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace GuitarAR.Modes.Amp
{
    /// <summary>
    /// A knob on the panel. Press it and slide up or right to turn it up, down or left to turn it down.
    /// The buttons below it change it in small steps, for when sliding is fiddly.
    /// </summary>
    public sealed class AmpKnob : MonoBehaviour, IInitializePotentialDragHandler, IBeginDragHandler, IDragHandler
    {
        /// <summary>From 7 o'clock to 5 o'clock, as on a real amp.</summary>
        public const float Sweep = 300;
        const float PixelsForAll = 260, ButtonStep = 0.05f;

        [SerializeField] RectTransform dial;
        [SerializeField] Button less, more;
        [SerializeField] TMP_Text number;

        float _value, _startValue;
        Vector2 _start;

        public event Action<float> Turned;

        public float Value
        {
            get => _value;
            set
            {
                _value = Mathf.Clamp01(value);
                dial.localRotation = Quaternion.Euler(0, 0, Angle(_value));
                number.text = (_value * 10).ToString("0.0", System.Globalization.CultureInfo.InvariantCulture);
            }
        }

        public static float Angle(float value) => Sweep * (0.5f - value);

        void Awake()
        {
            less.onClick.AddListener(() => Turn(_value - ButtonStep));
            more.onClick.AddListener(() => Turn(_value + ButtonStep));
        }

        void Turn(float value)
        {
            Value = value;
            Turned?.Invoke(_value);
        }

        public void OnInitializePotentialDrag(PointerEventData e)
        {
            // Without this, the first centimetre of sliding would do nothing.
            e.useDragThreshold = false;
        }

        public void OnBeginDrag(PointerEventData e)
        {
            _startValue = _value;
            TryPlace(e, e.pressPosition, out _start);
        }

        public void OnDrag(PointerEventData e)
        {
            if (!TryPlace(e, e.position, out Vector2 now)) return;
            Vector2 moved = now - _start;
            Turn(_startValue + (moved.x + moved.y) / PixelsForAll);
        }

        bool TryPlace(PointerEventData e, Vector2 screen, out Vector2 place) =>
            RectTransformUtility.ScreenPointToLocalPointInRectangle((RectTransform)transform, screen, e.pressEventCamera, out place);
    }
}
