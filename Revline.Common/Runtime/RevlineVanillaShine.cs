using System.Collections.Generic;
using Reptile;
using UnityEngine;

namespace Revline.Common
{
    public static class RevlineVanillaShine
    {
        private const string Bundle = "common_assets";
        private const string ShineName = "Shine";
        private static readonly Dictionary<string, Transform> Sources = new Dictionary<string, Transform>();

        public static void Apply(Transform anchor, string vanillaPrefab)
        {
            if (anchor == null)
                return;
            var source = GetSource(vanillaPrefab);
            if (source == null)
                return;
            var shine = Object.Instantiate(source.gameObject, anchor, false).transform;
            shine.name = ShineName;
            shine.localPosition = Vector3.zero;
            shine.localRotation = Quaternion.identity;
            shine.localScale = Vector3.one;
        }

        private static Transform GetSource(string vanillaPrefab)
        {
            Transform source;
            if (Sources.TryGetValue(vanillaPrefab, out source) && source != null)
                return source;
            source = null;
            try
            {
                var core = Core.Instance;
                var prefab = core != null && core.Assets != null ? core.Assets.LoadAssetFromBundle<GameObject>(Bundle, vanillaPrefab) : null;
                if (prefab != null)
                    source = FindChild(prefab.transform, ShineName);
            }
            catch (System.Exception exception)
            {
                Debug.LogWarning("Could not load the game's " + vanillaPrefab + " shine: " + exception.Message);
            }
            Sources[vanillaPrefab] = source;
            return source;
        }

        private static Transform FindChild(Transform root, string name)
        {
            for (var i = 0; i < root.childCount; i++)
            {
                var child = root.GetChild(i);
                if (child.name == name)
                    return child;
                var nested = FindChild(child, name);
                if (nested != null)
                    return nested;
            }
            return null;
        }
    }
}
