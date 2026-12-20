#if PLUGIN
using System.Collections.Generic;
using TMPro;
using UnityEngine;

namespace Revline.Common
{
    public static class RevlineTextOutline
    {
        private const string MaterialAssetPath = "assets/revlinemain/textoutline/revlinetextoutline.mat";
        private const int FontSamplingPointSize = 90;
        private const int FontAtlasPadding = 32;
        private const int FontAtlasSize = 2048;
        private static Material _baseMaterial;
        private static readonly Dictionary<string, Material> Materials = new Dictionary<string, Material>();
        private static readonly List<Vector3> Vertices = new List<Vector3>();
        private static readonly List<Vector3> Normals = new List<Vector3>();
        private static readonly List<Vector4> Tangents = new List<Vector4>();
        private static readonly List<Vector2> Uvs0 = new List<Vector2>();
        private static readonly List<Vector2> Uvs2 = new List<Vector2>();
        private static readonly List<Color32> Colors = new List<Color32>();
        private static readonly List<int> Triangles = new List<int>();

        public static TMP_FontAsset CreateFontAsset(Font sourceFont)
        {
            return TMP_FontAsset.CreateFontAsset(sourceFont, FontSamplingPointSize, FontAtlasPadding, UnityEngine.TextCore.LowLevel.GlyphRenderMode.SDFAA, FontAtlasSize, FontAtlasSize, AtlasPopulationMode.Dynamic, true);
        }

        public static Vector2[] CreateOffsets(float outline, Vector2 shadow)
        {
            var diagonal = outline * 5f / 6f;
            var ring = new[]
            {
                new Vector2(-outline, 0f),
                new Vector2(outline, 0f),
                new Vector2(0f, -outline),
                new Vector2(0f, outline),
                new Vector2(-diagonal, -diagonal),
                new Vector2(-diagonal, diagonal),
                new Vector2(diagonal, -diagonal),
                new Vector2(diagonal, diagonal)
            };
            var hasShadow = shadow != Vector2.zero;
            var offsets = new Vector2[hasShadow ? ring.Length * 2 + 1 : ring.Length];
            for (var index = 0; index < ring.Length; index++)
            {
                offsets[index] = ring[index];
                if (hasShadow)
                    offsets[ring.Length + 1 + index] = shadow + ring[index];
            }
            if (hasShadow)
                offsets[ring.Length] = shadow;
            return offsets;
        }

        public static Material GetMaterial(TMP_FontAsset font, float fontSize, float outline, Vector2 shadow)
        {
            var key = font.GetInstanceID() + "|" + fontSize + "|" + outline + "|" + shadow.x + "|" + shadow.y;
            if (Materials.TryGetValue(key, out var material) && material != null)
                return material;

            material = new Material(LoadBaseMaterial());
            var source = font.material;
            var scale = font.faceInfo.pointSize / (source.GetFloat(ShaderUtilities.ID_GradientScale) * fontSize);
            var width = outline * scale * 0.5f;
            material.name = font.name + " Outline";
            material.SetTexture(ShaderUtilities.ID_MainTex, source.GetTexture(ShaderUtilities.ID_MainTex));
            material.SetFloat(ShaderUtilities.ID_TextureWidth, source.GetFloat(ShaderUtilities.ID_TextureWidth));
            material.SetFloat(ShaderUtilities.ID_TextureHeight, source.GetFloat(ShaderUtilities.ID_TextureHeight));
            material.SetFloat(ShaderUtilities.ID_GradientScale, source.GetFloat(ShaderUtilities.ID_GradientScale));
            material.SetFloat(ShaderUtilities.ID_WeightNormal, source.GetFloat(ShaderUtilities.ID_WeightNormal));
            material.SetFloat(ShaderUtilities.ID_WeightBold, source.GetFloat(ShaderUtilities.ID_WeightBold));
            material.EnableKeyword(ShaderUtilities.Keyword_Ratios);
            material.SetFloat(ShaderUtilities.ID_ScaleRatio_A, 1f);
            material.SetFloat(ShaderUtilities.ID_ScaleRatio_C, 1f);
            material.SetFloat(ShaderUtilities.ID_FaceDilate, width);
            material.SetFloat(ShaderUtilities.ID_OutlineWidth, width);
            material.SetFloat(ShaderUtilities.ID_UnderlayDilate, width);
            material.SetFloat(ShaderUtilities.ID_UnderlayOffsetX, shadow.x * scale);
            material.SetFloat(ShaderUtilities.ID_UnderlayOffsetY, shadow.y * scale);
            Materials[key] = material;
            return material;
        }

        public static void RegisterMaterial(string name, TMP_Text text, float sizeScale, float outline, Vector2 shadow)
        {
            var hashCode = TMP_TextUtilities.GetSimpleHashCode(name);
            if (!MaterialReferenceManager.TryGetMaterial(hashCode, out _))
                MaterialReferenceManager.AddFontMaterial(hashCode, GetMaterial(text.font, text.fontSize, outline / sizeScale, shadow / sizeScale));
        }

        private static Material LoadBaseMaterial()
        {
            if (_baseMaterial == null)
            {
                ShaderUtilities.GetShaderPropertyIDs();
                _baseMaterial = CarExhaustEffects.LoadMainBundle().LoadAsset<Material>(MaterialAssetPath);
            }
            return _baseMaterial;
        }

        public static Mesh Bake(TMP_MeshInfo source, Vector2[] offsets, ref Mesh mesh)
        {
            if (mesh == null)
            {
                mesh = new Mesh();
                mesh.hideFlags = HideFlags.HideAndDontSave;
                mesh.MarkDynamic();
            }
            Vertices.Clear();
            Normals.Clear();
            Tangents.Clear();
            Uvs0.Clear();
            Uvs2.Clear();
            Colors.Clear();
            Triangles.Clear();
            var count = source.vertexCount;
            for (var copy = 0; copy <= offsets.Length; copy++)
            {
                var original = copy == offsets.Length;
                var offset = original ? Vector3.zero : (Vector3)offsets[copy];
                var start = Vertices.Count;
                for (var index = 0; index < count; index++)
                {
                    Vertices.Add(source.vertices[index] + offset);
                    Normals.Add(source.normals[index]);
                    Tangents.Add(source.tangents[index]);
                    Uvs0.Add(source.uvs0[index]);
                    Uvs2.Add(source.uvs2[index]);
                    var color = source.colors32[index];
                    Colors.Add(original ? color : new Color32(0, 0, 0, color.a));
                }
                for (var index = 0; index < count; index += 4)
                {
                    Triangles.Add(start + index);
                    Triangles.Add(start + index + 1);
                    Triangles.Add(start + index + 2);
                    Triangles.Add(start + index + 2);
                    Triangles.Add(start + index + 3);
                    Triangles.Add(start + index);
                }
            }
            mesh.Clear();
            mesh.SetVertices(Vertices);
            mesh.SetNormals(Normals);
            mesh.SetTangents(Tangents);
            mesh.SetUVs(0, Uvs0);
            mesh.SetUVs(1, Uvs2);
            mesh.SetColors(Colors);
            mesh.SetTriangles(Triangles, 0);
            mesh.RecalculateBounds();
            return mesh;
        }
    }

    public class RevlineOutlinedText : TextMeshProUGUI
    {
        private Vector2[] _offsets;
        private float _outline;
        private Vector2 _shadow;
        private TMP_FontAsset _outlineFont;
        private float _outlineFontSize;
        private bool _useMaterial;
        private Mesh[] _meshes = new Mesh[1];
        private float _bakedScale;

        public void SetOutline(float outline, Vector2 shadow, bool useMaterial = true)
        {
            if (_offsets != null && outline == _outline && shadow == _shadow && useMaterial == _useMaterial && font == _outlineFont && fontSize == _outlineFontSize)
                return;
            if (_offsets == null || outline != _outline || shadow != _shadow)
                _offsets = RevlineTextOutline.CreateOffsets(outline, shadow);
            _outline = outline;
            _shadow = shadow;
            _useMaterial = useMaterial;
            _outlineFont = font;
            _outlineFontSize = fontSize;
            if (useMaterial)
                fontSharedMaterial = RevlineTextOutline.GetMaterial(font, fontSize, outline, shadow);
            ApplyOutline();
        }

        public void RefreshOutline()
        {
            if (_offsets != null)
                SetOutline(_outline, _shadow, _useMaterial);
        }

        protected override void OnEnable()
        {
            base.OnEnable();
            Canvas.willRenderCanvases += OnWillRenderCanvases;
        }

        protected override void OnDisable()
        {
            Canvas.willRenderCanvases -= OnWillRenderCanvases;
            base.OnDisable();
        }

        protected override void OnDestroy()
        {
            base.OnDestroy();
            for (var index = 0; index < _meshes.Length; index++)
            {
                if (_meshes[index] != null)
                    Destroy(_meshes[index]);
            }
        }

        private void OnWillRenderCanvases()
        {
            if (transform.lossyScale.y != _bakedScale)
                ApplyOutline();
        }

        protected override void GenerateTextMesh()
        {
            base.GenerateTextMesh();
            ApplyOutline();
        }

        public override void UpdateVertexData()
        {
            base.UpdateVertexData();
            ApplyOutline();
        }

        public override void UpdateVertexData(TMP_VertexDataUpdateFlags flags)
        {
            base.UpdateVertexData(flags);
            ApplyOutline();
        }

        private void ApplyOutline()
        {
            _bakedScale = transform.lossyScale.y;
            if (_offsets == null || m_textInfo == null || m_textInfo.characterCount == 0)
                return;
            var meshInfo = m_textInfo.meshInfo;
            if (_meshes.Length < meshInfo.Length)
                System.Array.Resize(ref _meshes, meshInfo.Length);
            for (var index = _useMaterial ? 1 : 0; index < meshInfo.Length; index++)
            {
                if (meshInfo[index].vertexCount == 0)
                    continue;
                var target = canvasRenderer;
                if (index > 0)
                {
                    var subText = index < m_subTextObjects.Length ? m_subTextObjects[index] : null;
                    if (subText == null || _useMaterial && subText.sharedMaterial != null && subText.sharedMaterial.IsKeywordEnabled(ShaderUtilities.Keyword_Outline))
                        continue;
                    target = subText.canvasRenderer;
                }
                target.SetMesh(RevlineTextOutline.Bake(meshInfo[index], _offsets, ref _meshes[index]));
            }
        }
    }
}
#endif
