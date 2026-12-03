using System.Collections.Generic;
using UnityEngine;

namespace SLA
{
    /// <summary>
    /// Every forged model (Assets/SLA/Art/Models), listed by the editor's PropPipeline.Sync into
    /// Resources/SLA/PropLibrary.asset. Spawn by name; attachment points are child transforms named Socket_*.
    /// </summary>
    public sealed class PropLibrary : ScriptableObject
    {
        public GameObject[] Models = new GameObject[0];

        static PropLibrary _i;
        static Dictionary<string, GameObject> _byName;
        public static PropLibrary I => _i ? _i : (_i = Resources.Load<PropLibrary>("SLA/PropLibrary"));

        public static bool Has(string name) { Index(); return _byName.ContainsKey(name); }

        /// <summary>An instance of the named model, or null when it has not been forged yet (the greybox then stands in).</summary>
        public static GameObject Spawn(string name, Transform parent = null)
        {
            Index();
            if (!_byName.TryGetValue(name, out var model)) return null;
            var go = Object.Instantiate(model, parent, false);
            go.name = name;
            return go;
        }

        /// <summary>A named child anywhere under root (moving parts: Slew, Jib, Drum, Fan_Top...).</summary>
        public static Transform Find(Transform root, string name)
        {
            foreach (var t in root.GetComponentsInChildren<Transform>(true)) if (t.name == name) return t;
            return null;
        }

        public static Transform Socket(Transform root, string name)
        {
            string full = "Socket_" + name;
            foreach (var t in root.GetComponentsInChildren<Transform>(true)) if (t.name == full) return t;
            return null;
        }

        static void Index()
        {
            if (_byName != null) return;
            _byName = new Dictionary<string, GameObject>();
            if (I == null) return;
            foreach (var m in I.Models) if (m) _byName[m.name] = m;
        }
    }
}
