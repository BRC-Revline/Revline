using System.Collections.Generic;
using UnityEngine;

namespace Revline.Plugin
{
    internal sealed class ItemRuntimeMaterialCleanup : MonoBehaviour
    {
        private readonly List<Material> _materials = new List<Material>();

        public void Track(Material material)
        {
            if (material != null)
                _materials.Add(material);
        }

        private void OnDestroy()
        {
            for (var i = 0; i < _materials.Count; i++)
            {
                if (_materials[i] != null)
                    Destroy(_materials[i]);
            }
            _materials.Clear();
        }
    }

    internal static class ItemVisualUtility
    {


        internal static void CopyRenderHierarchy(Transform source, Transform targetParent, Texture2D mainTexture, ItemRuntimeMaterialCleanup materialCleanup, bool preserveSourceMaterials = false)
        {
            if (source == null || targetParent == null)
                return;

            var node = new GameObject(source.name);
            var target = node.transform;
            target.SetParent(targetParent, false);
            target.localPosition = source.localPosition;
            target.localRotation = source.localRotation;
            target.localScale = source.localScale;

            var sourceMeshRenderer = source.GetComponent<MeshRenderer>();
            var sourceFilter = source.GetComponent<MeshFilter>();
            if (sourceMeshRenderer != null && sourceFilter != null && sourceFilter.sharedMesh != null)
            {
                var targetFilter = node.AddComponent<MeshFilter>();
                targetFilter.sharedMesh = sourceFilter.sharedMesh;

                var targetRenderer = node.AddComponent<MeshRenderer>();
                CopyRendererSettings(sourceMeshRenderer, targetRenderer);
                if (preserveSourceMaterials)
                    AssignSourceMaterials(targetRenderer, sourceMeshRenderer.sharedMaterials, mainTexture, materialCleanup);
                else
                    AssignBoostShaderMaterials(targetRenderer, sourceMeshRenderer.sharedMaterials, mainTexture, materialCleanup);
            }

            var sourceSkinned = source.GetComponent<SkinnedMeshRenderer>();
            if (sourceSkinned != null && sourceSkinned.sharedMesh != null)
            {
                var targetRenderer = node.AddComponent<SkinnedMeshRenderer>();
                targetRenderer.sharedMesh = sourceSkinned.sharedMesh;
                targetRenderer.localBounds = sourceSkinned.localBounds;
                targetRenderer.updateWhenOffscreen = true;
                CopyRendererSettings(sourceSkinned, targetRenderer);
                if (preserveSourceMaterials)
                    AssignSourceMaterials(targetRenderer, sourceSkinned.sharedMaterials, mainTexture, materialCleanup);
                else
                    AssignBoostShaderMaterials(targetRenderer, sourceSkinned.sharedMaterials, mainTexture, materialCleanup);
            }

            for (var childIndex = 0; childIndex < source.childCount; childIndex++)
                CopyRenderHierarchy(source.GetChild(childIndex), target, mainTexture, materialCleanup, preserveSourceMaterials);
        }

        private static void CopyRendererSettings(Renderer source, Renderer target)
        {
            target.enabled = true; 
            target.shadowCastingMode = source.shadowCastingMode;
            target.receiveShadows = source.receiveShadows;
            target.lightProbeUsage = source.lightProbeUsage;
            target.reflectionProbeUsage = source.reflectionProbeUsage;
            target.sortingLayerID = source.sortingLayerID;
            target.sortingOrder = source.sortingOrder;
        }

        private static void AssignSourceMaterials(Renderer renderer, Material[] sourceMaterials, Texture2D mainTexture, ItemRuntimeMaterialCleanup materialCleanup)
        {
            var count = sourceMaterials != null && sourceMaterials.Length > 0 ? sourceMaterials.Length : 1;
            var materials = new Material[count];

            for (var materialIndex = 0; materialIndex < count; materialIndex++)
            {
                var sourceMaterial = sourceMaterials != null && materialIndex < sourceMaterials.Length ? sourceMaterials[materialIndex] : null;
                if (sourceMaterial == null)
                    continue;

                var material = new Material(sourceMaterial);
                if (mainTexture != null)
                {
                    if (material.HasProperty("_MainTex"))
                    {
                        material.SetTexture("_MainTex", mainTexture);
                        material.SetTextureScale("_MainTex", Vector2.one);
                        material.SetTextureOffset("_MainTex", Vector2.zero);
                    }
                    if (material.HasProperty("_BaseMap"))
                        material.SetTexture("_BaseMap", mainTexture);
                }

                if (RevlineItemAssets.LandMineEmissionTexture != null)
                {
                    if (material.HasProperty("_EmissionMap"))
                        material.SetTexture("_EmissionMap", RevlineItemAssets.LandMineEmissionTexture);
                    if (material.HasProperty("_EmissionTex"))
                        material.SetTexture("_EmissionTex", RevlineItemAssets.LandMineEmissionTexture);
                }
                if (RevlineItemAssets.LandMineGlowTexture != null && material.HasProperty("_GlowTex"))
                    material.SetTexture("_GlowTex", RevlineItemAssets.LandMineGlowTexture);

                materials[materialIndex] = material;
                materialCleanup?.Track(material);
            }

            renderer.materials = materials;
            renderer.SetPropertyBlock(null);
        }

        private static void AssignBoostShaderMaterials(Renderer renderer, Material[] sourceMaterials, Texture2D mainTexture, ItemRuntimeMaterialCleanup materialCleanup)
        {
            var count = sourceMaterials != null && sourceMaterials.Length > 0 ? sourceMaterials.Length : 1;
            var materials = new Material[count];

            for (var materialIndex = 0; materialIndex < count; materialIndex++)
            {
                Material material = null;
                if (RevlineItemAssets.VanillaBoostChargeMaterial != null)
                    material = new Material(RevlineItemAssets.VanillaBoostChargeMaterial);
                else if (sourceMaterials != null && materialIndex < sourceMaterials.Length && sourceMaterials[materialIndex] != null)
                    material = new Material(sourceMaterials[materialIndex]);

                if (material == null)
                    continue;

                if (mainTexture != null)
                {
                    if (material.HasProperty("_MainTex"))
                    {
                        material.SetTexture("_MainTex", mainTexture);
                        material.SetTextureScale("_MainTex", Vector2.one);
                        material.SetTextureOffset("_MainTex", Vector2.zero);
                    }
                    if (material.HasProperty("_BaseMap"))
                        material.SetTexture("_BaseMap", mainTexture);
                }

                if (RevlineItemAssets.GameplayRampTexture != null && material.HasProperty("_RampTex"))
                    material.SetTexture("_RampTex", RevlineItemAssets.GameplayRampTexture);

                if (material.HasProperty("_Color"))
                    material.SetColor("_Color", Color.white);

                materials[materialIndex] = material;
                materialCleanup?.Track(material);
            }

            renderer.materials = materials;
            renderer.SetPropertyBlock(null);
        }

        internal static Vector3 GetRenderedCenter(GameObject item)
        {
            Bounds bounds;
            return TryGetRenderedBounds(item, out bounds) ? bounds.center : item.transform.position;
        }

        private static bool TryGetRenderedBounds(GameObject item, out Bounds bounds)
        {
            bounds = new Bounds();
            if (item == null)
                return false;

            var renderers = item.GetComponentsInChildren<Renderer>(true);
            var hasBounds = false;
            for (var index = 0; index < renderers.Length; index++)
            {
                var renderer = renderers[index];
                if (renderer == null || !renderer.enabled || renderer is ParticleSystemRenderer || renderer is TrailRenderer)
                    continue;

                if (!hasBounds)
                {
                    bounds = renderer.bounds;
                    hasBounds = true;
                }
                else
                {
                    bounds.Encapsulate(renderer.bounds);
                }
            }

            return hasBounds;
        }

        internal static void PlaceRenderedCenterAt(GameObject item, Vector3 position)
        {
            if (item == null)
                return;
            var renderers = item.GetComponentsInChildren<Renderer>(true);
            var hasBounds = false;
            var bounds = new Bounds();
            for (var index = 0; index < renderers.Length; index++)
            {
                var renderer = renderers[index];
                if (renderer == null)
                    continue;
                if (!hasBounds)
                {
                    bounds = renderer.bounds;
                    hasBounds = true;
                }
                else
                {
                    bounds.Encapsulate(renderer.bounds);
                }
            }
            if (hasBounds)
                item.transform.position += position - bounds.center;

        }

    }
}
