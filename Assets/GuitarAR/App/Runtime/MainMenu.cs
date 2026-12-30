using System.Collections.Generic;
using GuitarAR.Hands;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace GuitarAR.App
{
    /// <summary>
    /// A small panel off to the player's left, away from the strumming hand. The mode buttons are
    /// created from whatever modes are installed.
    /// </summary>
    public sealed class MainMenu : MonoBehaviour
    {
        [SerializeField] Button buttonTemplate;
        [SerializeField] RectTransform modeList;
        [SerializeField] TMP_Text status;
        [SerializeField] Button viewButton, biggerButton, smallerButton, closerButton, fartherButton, recentreButton;
        [SerializeField, Tooltip("Where the menu sits relative to the player when the app starts.")]
        Vector3 offset = new Vector3(-0.42f, -0.18f, 0.5f);

        readonly Dictionary<PracticeMode, Image> _modeButtons = new Dictionary<PracticeMode, Image>();
        static readonly Color Off = new Color(0.20f, 0.22f, 0.28f), On = new Color(0.16f, 0.50f, 0.38f);

        PracticeContext _context;
        GiantHandStage _stage;
        float _placeAfter = 0.5f;

        public void Initialise(PracticeContext context, GiantHandStage stage)
        {
            _context = context;
            _stage = stage;

            viewButton.onClick.AddListener(() =>
            {
                stage.View = stage.View == GiantHandView.Mirror ? GiantHandView.SameAsMine : GiantHandView.Mirror;
                RefreshView();
            });
            biggerButton.onClick.AddListener(() => stage.Scale += 0.5f);
            smallerButton.onClick.AddListener(() => stage.Scale -= 0.5f);
            closerButton.onClick.AddListener(() => stage.Distance -= 0.5f);
            fartherButton.onClick.AddListener(() => stage.Distance += 0.5f);
            recentreButton.onClick.AddListener(() =>
            {
                stage.Recentre();
                Place();
            });

            foreach (PracticeMode mode in context.Modes.Available)
            {
                Button button = Instantiate(buttonTemplate, modeList);
                button.name = mode.DisplayName;
                button.GetComponentInChildren<TMP_Text>().text = mode.DisplayName;
                button.gameObject.SetActive(true);
                button.onClick.AddListener(() => context.Modes.Toggle(mode));
                _modeButtons[mode] = button.GetComponent<Image>();
            }
            context.Modes.Changed += RefreshModes;
            RefreshModes();
            RefreshView();
        }

        void OnDestroy()
        {
            if (_context != null) _context.Modes.Changed -= RefreshModes;
        }

        void Update()
        {
            if (_context == null) return;

            // Head tracking takes a moment to start, so placing the menu at once would put it on the floor.
            if (_placeAfter > 0f)
            {
                _placeAfter -= Time.unscaledDeltaTime;
                if (_placeAfter <= 0f) Place();
            }

            HandFrame left = _context.Hands.GetRaw(Side.Left), right = _context.Hands.GetRaw(Side.Right);
            status.text = !_stage.IsPlaced
                ? "Hold both hands up in view to begin"
                : left.IsTracked && right.IsTracked ? "Both hands visible"
                : left.IsTracked ? "Can't see your right hand"
                : right.IsTracked ? "Can't see your left hand"
                : "Can't see your hands";
        }

        void Place()
        {
            Transform head = _context.Head;
            Vector3 facing = Vector3.ProjectOnPlane(head.forward, Vector3.up);
            if (facing.sqrMagnitude < 0.04f) facing = Vector3.ProjectOnPlane(head.up, Vector3.up);
            transform.position = head.position + Quaternion.LookRotation(facing) * offset;
            transform.rotation = Quaternion.LookRotation(transform.position - head.position);
        }

        void RefreshModes()
        {
            foreach (var pair in _modeButtons) pair.Value.color = _context.Modes.IsRunning(pair.Key) ? On : Off;
        }

        void RefreshView() =>
            viewButton.GetComponentInChildren<TMP_Text>().text =
                _stage.View == GiantHandView.Mirror ? "View: mirror" : "View: like mine";
    }
}
