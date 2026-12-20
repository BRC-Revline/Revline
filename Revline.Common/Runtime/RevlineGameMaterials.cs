using System.Collections.Generic;
using Reptile;
using UnityEngine;

namespace Revline.Common
{
    public static class RevlineGameMaterials
    {
        private const string Bundle = "common_assets";
        private static readonly string[] Names =
        {
            "musicCollectableMat",
            "musicCollectableShineMat",
            "MusicCollectableMiniDiscTransperantMat",
            "GraffitiCollectableMaterial"
        };
        private static readonly Dictionary<string, Material> Cache = new Dictionary<string, Material>();

        public static void Apply(Transform root)
        {
            if (root == null)
                return;
            var renderers = root.GetComponentsInChildren<Renderer>(true);
            for (var i = 0; i < renderers.Length; i++)
            {
                var renderer = renderers[i];
                var materials = renderer.sharedMaterials;
                var changed = false;
                for (var j = 0; j < materials.Length; j++)
                {
                    var material = materials[j] != null ? Get(materials[j].name) : null;
                    if (material == null)
                        continue;
                    materials[j] = material;
                    changed = true;
                }
                if (changed)
                    renderer.sharedMaterials = materials;
            }
        }

        private static Material Get(string name)
        {
            if (System.Array.IndexOf(Names, name) < 0)
                return null;
            Material material;
            if (Cache.TryGetValue(name, out material) && material != null)
                return material;
            material = null;
            try
            {
                var core = Core.Instance;
                if (core != null && core.Assets != null)
                    material = core.Assets.LoadAssetFromBundle<Material>(Bundle, name);
            }
            catch (System.Exception exception)
            {
                Debug.LogWarning("Could not load the game's " + name + " material: " + exception.Message);
            }
            Cache[name] = material;
            return material;
        }
    }
}
