using UnityEngine;

namespace GuitarAR
{
    /// <summary>
    /// Base class for every feature that the player can switch on: tuner, sheet music, recording,
    /// jam, teaching and so on. See Assets/GuitarAR/Modes/README.md for how to add one without
    /// touching anybody else's files.
    /// </summary>
    public abstract class PracticeMode : MonoBehaviour
    {
        [SerializeField] string displayName = "Unnamed mode";
        [SerializeField, Tooltip("Position in the menu, lowest first.")] int menuOrder = 100;
        [SerializeField, Tooltip("Exclusive modes close each other. Leave off for tools that work alongside others.")]
        bool exclusive;

        public string DisplayName => displayName;
        public int MenuOrder => menuOrder;
        public bool Exclusive => exclusive;
        protected PracticeContext Context { get; private set; }

        internal void Enter(PracticeContext context)
        {
            Context = context;
            OnEnter();
        }

        internal void Exit() => OnExit();

        /// <summary>Called once, after the prefab has been created and Context is ready.</summary>
        protected abstract void OnEnter();

        /// <summary>Called once, just before the mode's objects are destroyed.</summary>
        protected virtual void OnExit() { }

        /// <summary>Lets a mode switch itself off, for example when a lesson ends.</summary>
        protected void Close() => Context.Modes.Stop(this);
    }

    /// <summary>What the base app offers to every mode.</summary>
    public sealed class PracticeContext
    {
        public PracticeContext(HandTracker hands, ModeHost modes, Transform head, IHandTrackingOptions options)
        {
            Hands = hands;
            Modes = modes;
            Head = head;
            TrackingOptions = options;
        }

        public HandTracker Hands { get; }
        public ModeHost Modes { get; }
        public Transform Head { get; }
        public IHandTrackingOptions TrackingOptions { get; }
        public GuitarNeck Neck { get; } = new GuitarNeck();
        public GuitarMicrophone Microphone => GuitarMicrophone.Shared;
    }

    /// <summary>Headset hand tracking settings that a mode may change while it runs.</summary>
    public interface IHandTrackingOptions
    {
        /// <summary>Meta's Fast Motion Mode: follows quick strumming better, but may shake more.</summary>
        bool FastMotion { get; set; }
    }
}
