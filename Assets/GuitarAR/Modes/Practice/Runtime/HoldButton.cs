using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace GuitarAR.Modes.Practice
{
    /// <summary>Presses its button again and again while it is held, for stepping through many bars.</summary>
    [RequireComponent(typeof(Button))]
    sealed class HoldButton : MonoBehaviour, IPointerDownHandler, IPointerUpHandler, IPointerExitHandler
    {
        const float FirstAfter = 0.5f, ThenEvery = 0.12f;

        Button _button;
        float _next = float.PositiveInfinity;

        void Awake() => _button = GetComponent<Button>();
        void OnDisable() => _next = float.PositiveInfinity;

        public void OnPointerDown(PointerEventData data) => _next = Time.unscaledTime + FirstAfter;
        public void OnPointerUp(PointerEventData data) => _next = float.PositiveInfinity;
        public void OnPointerExit(PointerEventData data) => _next = float.PositiveInfinity;

        void Update()
        {
            if (Time.unscaledTime < _next) return;
            _next = Time.unscaledTime + ThenEvery;
            if (_button.interactable) _button.onClick.Invoke();
        }
    }
}
