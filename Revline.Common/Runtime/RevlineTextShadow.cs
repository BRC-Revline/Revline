#if PLUGIN
using System.Collections.Generic;
using TMPro;
using UnityEngine;

namespace Revline.Common
{
    public static class RevlineTextShadow
    {
        private const int AtlasPadding = 16;
        private static readonly Dictionary<string, Material> _materials = new Dictionary<string, Material>();
        private static readonly Dictionary<Material, Material> _sources = new Dictionary<Material, Material>();

        public static TMP_FontAsset CreateFontAsset(Font sourceFont)
        {
            return TMP_FontAsset.CreateFontAsset(sourceFont, 90, AtlasPadding, UnityEngine.TextCore.LowLevel.GlyphRenderMode.SDFAA, 2048, 2048, AtlasPopulationMode.Dynamic, true);
        }

        public static void Apply(TMP_Text shadow, float thickness)
        {
            if (shadow == null || shadow.font == null)
                return;
            var source = shadow.fontSharedMaterial;
            if (source == null)
                return;
            if (_sources.TryGetValue(source, out var original) && original != null)
                source = original;
            ShaderUtilities.GetShaderPropertyIDs();
            if (!source.HasProperty(ShaderUtilities.ID_GradientScale) || !source.HasProperty(ShaderUtilities.ID_FaceDilate))
                return;

            var key = source.GetInstanceID() + "|" + shadow.fontSize + "|" + thickness;
            if (!_materials.TryGetValue(key, out var material) || material == null)
            {
                var scale = shadow.font.faceInfo.pointSize / (source.GetFloat(ShaderUtilities.ID_GradientScale) * Mathf.Max(0.0001f, shadow.fontSize));
                material = new Material(source);
                material.name = source.name + " Shadow";
                material.EnableKeyword(ShaderUtilities.Keyword_Ratios);
                material.SetFloat(ShaderUtilities.ID_FaceDilate, source.GetFloat(ShaderUtilities.ID_FaceDilate) + thickness * scale);
                _materials[key] = material;
                _sources[material] = source;
            }
            shadow.fontSharedMaterial = material;
        }
    }
}
#endif
