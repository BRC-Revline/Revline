using UnityEngine;

namespace Revline.UnlockedToolbox
{
    [AddComponentMenu("Revline/Unlocks/Graffiti Collectable")]
    public sealed class RevlineGraffitiCollectable : RevlineUnlockCollectable
    {
        [Tooltip("The Revline graffiti this collectable unlocks in the phone's graffiti app.")]
        public RevlineGraffitiId Graffiti = RevlineGraffitiId.RevetteGraff1;
        [Tooltip("The renderer. The renderer that shows the graffiti, the renderer created especially to render graffiti, graffiti renderer. It is scaled for the graffiti's size and given its texture in game, like the vanilla graffiti collectables.")]
        public Renderer GraffitiRenderer;

#if UNITY_EDITOR
        private static readonly string[] PreviewTextures =
        {
            "REVLINEGrafTex_M",
            "REVLINEGrafTex_L",
            "SMOKEOUTGrafTex_XL",
            "DEADLINEGrafTex_M",
            "REVUPGrafTex_L",
            "BATBRATGrafTex_XL",
            "FUN2RUNGrafTex_M",
            "FUSIONGrafTex_L",
            "TRANSRIGHTSGrafTex_L",
            "FREESOULGrafTex_XL"
        };

        private void OnValidate()
        {
            var index = (int)Graffiti;
            if (GraffitiRenderer == null || index < 0 || index >= PreviewTextures.Length)
                return;

            var textureName = PreviewTextures[index];
            if (textureName.EndsWith("_XL"))
                GraffitiRenderer.transform.localScale = new Vector3(2f, 0.5f, 1f);
            else if (textureName.EndsWith("_L"))
                GraffitiRenderer.transform.localScale = new Vector3(2f, 1f, 1f);
            else
                GraffitiRenderer.transform.localScale = Vector3.one;

            Texture2D texture = null;
            foreach (var guid in UnityEditor.AssetDatabase.FindAssets(textureName + " t:Texture2D"))
            {
                var path = UnityEditor.AssetDatabase.GUIDToAssetPath(guid);
                if (System.IO.Path.GetFileNameWithoutExtension(path) != textureName)
                    continue;
                texture = UnityEditor.AssetDatabase.LoadAssetAtPath<Texture2D>(path);
                break;
            }

            var property = "_MainTex";
            var material = GraffitiRenderer.sharedMaterial;
            if (material != null && !material.HasProperty(property))
            {
                var shader = material.shader;
                for (var i = 0; i < shader.GetPropertyCount(); i++)
                {
                    if ((shader.GetPropertyFlags(i) & UnityEngine.Rendering.ShaderPropertyFlags.MainTexture) == 0)
                        continue;
                    property = shader.GetPropertyName(i);
                    break;
                }
            }

            var block = new MaterialPropertyBlock();
            GraffitiRenderer.GetPropertyBlock(block);
            if (texture != null)
                block.SetTexture(property, texture);
            else
                block.Clear();
            GraffitiRenderer.SetPropertyBlock(block);
        }
#endif
    }
}
