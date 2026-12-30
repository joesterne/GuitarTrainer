using GuitarAR.Hands;
using GuitarAR.MetaXR;
using UnityEngine;

namespace GuitarAR.App
{
    /// <summary>Starts the app: connects the headset's hands to everything that uses them.</summary>
    public sealed class GuitarARApp : MonoBehaviour
    {
        [SerializeField] HandTracker hands;
        [SerializeField] MetaHandPoseSource metaHands;
        [SerializeField] GiantHandStage stage;
        [SerializeField] ModeHost modes;
        [SerializeField] MainMenu menu;
        [SerializeField] Transform head;

        [SerializeField, Tooltip("In the editor only: use a made-up guitarist when no headset or simulator is running.")]
        bool demoHandsInEditor = true;

        public PracticeContext Context { get; private set; }

        void Start()
        {
            Context = new PracticeContext(hands, modes, head, metaHands);
            hands.Source = metaHands;
            modes.Initialise(Context);
            menu.Initialise(Context, stage);

#if UNITY_EDITOR
            if (demoHandsInEditor && !metaHands.IsAvailable)
            {
                Debug.Log("No headset or simulator found, so Guitar AR is showing demo hands.");
                hands.Source = new DemoHands();
                if (head.position.y < 0.5f) head.position = new Vector3(0f, 1.5f, 0f);
            }
#endif
        }
    }
}
