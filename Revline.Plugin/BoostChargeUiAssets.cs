using System;
using System.IO;
using System.Reflection;
using UnityEngine;

namespace Revline.Plugin
{
    internal static class BoostChargeUiAssets
    {
        private const int MeshMagic = 0x524D4553;
        private const int AnimationMagic = 0x5242414E;
        private static readonly int MainTexId = Shader.PropertyToID("_MainTex");
        private static readonly int RampTexId = Shader.PropertyToID("_RampTex");
        private static readonly int ColorId = Shader.PropertyToID("_Color");
        private static bool _loadAttempted;
        private static Mesh _mesh;
        private static Texture2D _regularTexture;
        private static Texture2D _bigTexture;
        private static Texture2D _rampTexture;
        private static Material _regularMaterial;
        private static Material _bigMaterial;
        private static BoostChargeAnimationData _animation;

        internal static GameObject Create(bool big, Vector3 position)
        {
            if (!LoadAssets())
                return null;

            var model = new GameObject(big ? "Big Boost Counter Model" : "Boost Counter Model");
            model.transform.position = position;

            var parented = new GameObject("boostChargeParented");
            parented.transform.SetParent(model.transform, false);
            parented.transform.localRotation = new Quaternion(0.7071068f, 0f, 0f, 0.7071068f);

            var root = new GameObject("root");
            root.transform.SetParent(parented.transform, false);

            var meshObject = new GameObject("mesh");
            meshObject.transform.SetParent(root.transform, false);
            meshObject.transform.localPosition = new Vector3(-1.137763e-15f, -4.541874e-09f, 1.157015e-08f);
            meshObject.transform.localRotation = new Quaternion(0f, 0f, 0.7071068f, 0.7071068f);
            meshObject.transform.localScale = Vector3.one;

            var filter = meshObject.AddComponent<MeshFilter>();
            filter.sharedMesh = _mesh;
            var renderer = meshObject.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = big ? _bigMaterial : _regularMaterial;

            var animation = model.AddComponent<BoostChargeUiAnimation>();
            animation.Initialize(root.transform, _animation);
            return model;
        }

        private static bool LoadAssets()
        {
            if (_mesh != null && _regularMaterial != null && _bigMaterial != null && _animation != null)
                return true;
            if (_loadAttempted)
                return false;
            _loadAttempted = true;

            try
            {
                var assemblyDirectory = Path.GetDirectoryName(Assembly.GetExecutingAssembly().Location);
                var assetDirectory = Path.Combine(assemblyDirectory, "assets", "boostcharges");
                _mesh = LoadMesh(Path.Combine(assetDirectory, "boostChargeMesh.revmeshraw"));
                _regularTexture = LoadTexture(Path.Combine(assetDirectory, "boostChargeTex.png"), "boostChargeTex");
                _bigTexture = LoadTexture(Path.Combine(assetDirectory, "boostChargeBigTex.png"), "boostChargeBigTex");
                _rampTexture = LoadTexture(Path.Combine(assetDirectory, "gameplayRamp.png"), "gameplayRamp");
                _animation = LoadAnimation(Path.Combine(assetDirectory, "boostChargeAnimation.bin"));
                if (_mesh == null || _regularTexture == null || _bigTexture == null || _animation == null)
                    return false;

                var shader = Shader.Find("Reptile/celShaderWithOutlineGPUInstancing");
                if (shader == null)
                    return false;

                _regularMaterial = CreateMaterial(shader, _regularTexture, "Revline Boost Charge Material");
                _bigMaterial = CreateMaterial(shader, _bigTexture, "Revline Big Boost Charge Material");
                return _regularMaterial != null && _bigMaterial != null;
            }
            catch (Exception exception)
            {
                Debug.LogError("[Revline] Failed to load packaged boost charge UI assets: " + exception);
                return false;
            }
        }

        private static Material CreateMaterial(Shader shader, Texture2D texture, string name)
        {
            var material = new Material(shader) { name = name, enableInstancing = true };
            if (material.HasProperty(MainTexId))
                material.SetTexture(MainTexId, texture);
            if (_rampTexture != null && material.HasProperty(RampTexId))
                material.SetTexture(RampTexId, _rampTexture);
            if (material.HasProperty(ColorId))
                material.SetColor(ColorId, Color.white);
            return material;
        }

        private static Texture2D LoadTexture(string path, string name)
        {
            if (!File.Exists(path))
                return null;
            var texture = new Texture2D(2, 2, TextureFormat.RGBA32, false) { name = name, filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp };
            if (!texture.LoadImage(File.ReadAllBytes(path), false))
            {
                UnityEngine.Object.Destroy(texture);
                return null;
            }
            return texture;
        }

        private static Mesh LoadMesh(string path)
        {
            if (!File.Exists(path))
                return null;

            using (var stream = File.OpenRead(path))
            using (var reader = new BinaryReader(stream))
            {
                if (reader.ReadInt32() != MeshMagic)
                    return null;
                var version = reader.ReadInt32();
                if (version != 2)
                    return null;
                var name = reader.ReadString();
                var vertexCount = reader.ReadInt32();
                var streamCount = reader.ReadInt32();
                var attributeCount = reader.ReadInt32();
                var attributes = new VertexAttributeInfo[attributeCount];
                var streamOffsets = new int[Math.Max(1, streamCount)];
                for (var index = 0; index < attributeCount; index++)
                {
                    var attribute = new VertexAttributeInfo
                    {
                        Attribute = reader.ReadInt32(),
                        Format = reader.ReadInt32(),
                        Dimension = reader.ReadInt32(),
                        Stream = reader.ReadInt32()
                    };
                    attribute.Offset = streamOffsets[attribute.Stream];
                    streamOffsets[attribute.Stream] += GetAttributeByteSize(attribute.Format, attribute.Dimension);
                    attributes[index] = attribute;
                }

                var streamData = new byte[streamCount][];
                var streamStrides = new int[streamCount];
                for (var index = 0; index < streamCount; index++)
                {
                    streamStrides[index] = reader.ReadInt32();
                    streamData[index] = reader.ReadBytes(reader.ReadInt32());
                }

                var indexFormat = reader.ReadInt32();
                var indexData = reader.ReadBytes(reader.ReadInt32());
                var subMeshCount = reader.ReadInt32();
                var subMeshes = new SubMeshInfo[subMeshCount];
                for (var index = 0; index < subMeshCount; index++)
                {
                    subMeshes[index] = new SubMeshInfo
                    {
                        IndexStart = reader.ReadInt32(),
                        IndexCount = reader.ReadInt32(),
                        BaseVertex = reader.ReadInt32(),
                        FirstVertex = reader.ReadInt32(),
                        VertexCount = reader.ReadInt32(),
                        Topology = reader.ReadInt32()
                    };
                }

                var vertices = new Vector3[vertexCount];
                var normals = new Vector3[vertexCount];
                var uv = new Vector2[vertexCount];
                var hasNormals = false;
                var hasUv = false;
                for (var attributeIndex = 0; attributeIndex < attributes.Length; attributeIndex++)
                {
                    var attribute = attributes[attributeIndex];
                    if (attribute.Format != 0 || attribute.Stream < 0 || attribute.Stream >= streamData.Length)
                        continue;
                    var data = streamData[attribute.Stream];
                    var stride = streamStrides[attribute.Stream];
                    for (var vertexIndex = 0; vertexIndex < vertexCount; vertexIndex++)
                    {
                        var offset = vertexIndex * stride + attribute.Offset;
                        if (attribute.Attribute == 0 && attribute.Dimension >= 3)
                            vertices[vertexIndex] = new Vector3(ReadFloat(data, offset), ReadFloat(data, offset + 4), ReadFloat(data, offset + 8));
                        else if (attribute.Attribute == 1 && attribute.Dimension >= 3)
                        {
                            normals[vertexIndex] = new Vector3(ReadFloat(data, offset), ReadFloat(data, offset + 4), ReadFloat(data, offset + 8));
                            hasNormals = true;
                        }
                        else if (attribute.Attribute == 4 && attribute.Dimension >= 2)
                        {
                            uv[vertexIndex] = new Vector2(ReadFloat(data, offset), ReadFloat(data, offset + 4));
                            hasUv = true;
                        }
                    }
                }

                var mesh = new Mesh { name = string.IsNullOrEmpty(name) ? "Revline Boost Charge Mesh" : name };
                mesh.vertices = vertices;
                if (hasNormals)
                    mesh.normals = normals;
                if (hasUv)
                    mesh.uv = uv;
                mesh.subMeshCount = subMeshCount;
                for (var subMeshIndex = 0; subMeshIndex < subMeshes.Length; subMeshIndex++)
                {
                    var subMesh = subMeshes[subMeshIndex];
                    var indices = new int[subMesh.IndexCount];
                    for (var index = 0; index < indices.Length; index++)
                    {
                        var sourceIndex = subMesh.IndexStart + index;
                        indices[index] = (indexFormat == 0 ? ReadUInt16(indexData, sourceIndex * 2) : ReadInt32(indexData, sourceIndex * 4)) + subMesh.BaseVertex;
                    }
                    mesh.SetTriangles(indices, subMeshIndex, false);
                }
                if (!hasNormals)
                    mesh.RecalculateNormals();
                mesh.RecalculateBounds();
                return mesh;
            }
        }

        private static BoostChargeAnimationData LoadAnimation(string path)
        {
            if (!File.Exists(path))
                return null;
            using (var stream = File.OpenRead(path))
            using (var reader = new BinaryReader(stream))
            {
                if (reader.ReadUInt32() != AnimationMagic)
                    return null;
                var sampleCount = reader.ReadInt32();
                var duration = reader.ReadSingle();
                var times = new float[sampleCount];
                var positions = new Vector3[sampleCount];
                var rotations = new Quaternion[sampleCount];
                var scales = new Vector3[sampleCount];
                for (var index = 0; index < sampleCount; index++)
                {
                    times[index] = reader.ReadSingle();
                    positions[index] = new Vector3(reader.ReadSingle(), reader.ReadSingle(), reader.ReadSingle());
                    rotations[index] = new Quaternion(reader.ReadSingle(), reader.ReadSingle(), reader.ReadSingle(), reader.ReadSingle());
                    scales[index] = new Vector3(reader.ReadSingle(), reader.ReadSingle(), reader.ReadSingle());
                }
                return new BoostChargeAnimationData(duration, times, positions, rotations, scales);
            }
        }

        private static int GetAttributeByteSize(int format, int dimension)
        {
            if (format == 0)
                return dimension * 4;
            if (format == 1 || format == 2 || format == 3 || format == 4 || format == 5)
                return dimension * 2;
            return dimension;
        }

        private static float ReadFloat(byte[] data, int offset)
        {
            return BitConverter.ToSingle(data, offset);
        }

        private static int ReadUInt16(byte[] data, int offset)
        {
            return data[offset] | (data[offset + 1] << 8);
        }

        private static int ReadInt32(byte[] data, int offset)
        {
            return data[offset] | (data[offset + 1] << 8) | (data[offset + 2] << 16) | (data[offset + 3] << 24);
        }

        private struct VertexAttributeInfo
        {
            public int Attribute;
            public int Format;
            public int Dimension;
            public int Stream;
            public int Offset;
        }

        private struct SubMeshInfo
        {
            public int IndexStart;
            public int IndexCount;
            public int BaseVertex;
            public int FirstVertex;
            public int VertexCount;
            public int Topology;
        }
    }

    internal sealed class BoostChargeUiAnimation : MonoBehaviour
    {
        private Transform _root;
        private BoostChargeAnimationData _data;

        internal void Initialize(Transform root, BoostChargeAnimationData data)
        {
            _root = root;
            _data = data;
            Apply();
        }

        private void Update()
        {
            Apply();
        }

        private void Apply()
        {
            if (_root == null || _data == null || _data.Count == 0 || _data.Duration <= 0f)
                return;
            var time = Mathf.Repeat(Time.unscaledTime, _data.Duration);
            var samplePosition = time * 60f;
            var first = Mathf.Clamp(Mathf.FloorToInt(samplePosition), 0, _data.Count - 1);
            var second = first + 1;
            if (second >= _data.Count)
                second = 0;
            var blend = samplePosition - Mathf.Floor(samplePosition);
            _root.localPosition = Vector3.LerpUnclamped(_data.Positions[first], _data.Positions[second], blend);
            _root.localRotation = Quaternion.SlerpUnclamped(_data.Rotations[first], _data.Rotations[second], blend);
            _root.localScale = Vector3.LerpUnclamped(_data.Scales[first], _data.Scales[second], blend);
        }
    }

    internal sealed class BoostChargeAnimationData
    {
        internal readonly float Duration;
        internal readonly float[] Times;
        internal readonly Vector3[] Positions;
        internal readonly Quaternion[] Rotations;
        internal readonly Vector3[] Scales;
        internal int Count => Positions.Length;

        internal BoostChargeAnimationData(float duration, float[] times, Vector3[] positions, Quaternion[] rotations, Vector3[] scales)
        {
            Duration = duration;
            Times = times;
            Positions = positions;
            Rotations = rotations;
            Scales = scales;
        }
    }
}
