using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace GuitarAR
{
    /// <summary>
    /// Finds every mode prefab in any folder named Resources/GuitarARModes and switches them on
    /// and off. Modes register by existing, so adding one never means editing a shared list or scene.
    /// </summary>
    public sealed class ModeHost : MonoBehaviour
    {
        public const string ResourcesFolder = "GuitarARModes";

        readonly Dictionary<PracticeMode, PracticeMode> _running = new Dictionary<PracticeMode, PracticeMode>();
        PracticeContext _context;

        public IReadOnlyList<PracticeMode> Available { get; private set; } = Array.Empty<PracticeMode>();

        /// <summary>Raised when a mode starts or stops.</summary>
        public event Action Changed;

        public void Initialise(PracticeContext context)
        {
            _context = context;
            SetAvailable(Resources.LoadAll<PracticeMode>(ResourcesFolder));
        }

        internal void SetAvailable(IEnumerable<PracticeMode> prefabs) =>
            Available = prefabs.OrderBy(m => m.MenuOrder).ThenBy(m => m.DisplayName, StringComparer.Ordinal).ToArray();

        public bool IsRunning(PracticeMode prefab) => _running.ContainsKey(prefab);

        public void Toggle(PracticeMode prefab)
        {
            if (IsRunning(prefab)) StopPrefab(prefab);
            else Start(prefab);
        }

        public void Start(PracticeMode prefab)
        {
            if (IsRunning(prefab)) return;
            if (prefab.Exclusive)
                foreach (PracticeMode other in _running.Keys.Where(m => m.Exclusive).ToArray())
                    StopPrefab(other);

            PracticeMode instance = Instantiate(prefab, transform);
            _running[prefab] = instance;
            try
            {
                instance.Enter(_context);
            }
            catch (Exception e)
            {
                // One broken mode must not take the rest of the app down with it.
                Debug.LogException(e, instance);
                StopPrefab(prefab);
                return;
            }
            Changed?.Invoke();
        }

        /// <summary>Stops a mode, given either its prefab or its running instance.</summary>
        public void Stop(PracticeMode mode)
        {
            foreach (var pair in _running)
            {
                if (pair.Key != mode && pair.Value != mode) continue;
                StopPrefab(pair.Key);
                return;
            }
        }

        void StopPrefab(PracticeMode prefab)
        {
            if (!_running.Remove(prefab, out PracticeMode instance)) return;
            try { instance.Exit(); }
            catch (Exception e) { Debug.LogException(e, instance); }
            if (Application.isPlaying) Destroy(instance.gameObject);
            else DestroyImmediate(instance.gameObject);
            Changed?.Invoke();
        }
    }
}
