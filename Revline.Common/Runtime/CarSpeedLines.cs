#if PLUGIN
using BepInEx;
#endif
using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using UnityEngine;

namespace Revline.Common
{
    [RequireComponent(typeof(Camera))]
    public sealed class CarSpeedLines : MonoBehaviour
    {
        private const string BundleName = "revline-speed-lines";
        private const string ShaderName = "Revline/AnimeSpeedLines";
        private const float SacredIntensity = 0.0300f;
        private const float UltraIntensity = 0.0425f;
        private const float EnterResponse = 8f;
        private const float ExitResponse = 5f;
        private static AssetBundle _bundle;
        private static Shader _shader;
        private static bool _loadAttempted;
        private Material _material;
        private float _intensity;
        private float _targetIntensity;

        private void Awake()
        {
            enabled = false;
        }

        public void SetFireState(bool sacredFire, bool ultraSacredFire)
        {
            _targetIntensity = ultraSacredFire ? UltraIntensity : sacredFire ? SacredIntensity : 0f;
            if (_targetIntensity > 0f && _material == null)
                InitializeMaterial();
            if (_material == null)
            {
                enabled = false;
                return;
            }

            var response = _targetIntensity > _intensity ? EnterResponse : ExitResponse;
            _intensity = Mathf.Lerp(_intensity, _targetIntensity, 1f - Mathf.Exp(-response * Time.unscaledDeltaTime));
            if (_targetIntensity <= 0f && _intensity < 0.003f)
                _intensity = 0f;
            enabled = _intensity > 0f;
            if (enabled)
                ApplyProperties(ultraSacredFire);
                
        }

        private void InitializeMaterial()
        {
            var shader = LoadShader();
            if (shader == null)
                return;
            _material = new Material(shader)
            {
                name = "Revline Anime Speed Lines",
                hideFlags = HideFlags.HideAndDontSave
            };
        }

        private void ApplyProperties(bool ultraSacredFire)
        {
            _material.SetColor("_Colour", new Color(1f, 1f, 1f, _intensity));
            _material.SetFloat("_SpeedLinesTiling", ultraSacredFire ? 142f : 122f);
            _material.SetFloat("_SpeedLinesRadialScale", ultraSacredFire ? 0.105f : 0.065f);
            _material.SetFloat("_SpeedLinesPower", ultraSacredFire ? 1.1f : 1.18f);
            _material.SetFloat("_SpeedLinesRemap", ultraSacredFire ? 0.75f : 0.8f);
            _material.SetFloat("_SpeedLinesAnimation", ultraSacredFire ? 5.4f : 3.7f);
            _material.SetFloat("_LineSharpness", ultraSacredFire ? 2.05f : 2.2f);
            _material.SetFloat("_LineFeather", ultraSacredFire ? 0.072f : 0.078f);
            _material.SetFloat("_LengthVariation", ultraSacredFire ? 0.62f : 0.72f);
            _material.SetFloat("_SpikeTaper", ultraSacredFire ? 2.55f : 2.75f);
            _material.SetFloat("_TailFeather", ultraSacredFire ? 0.36f : 0.4f);
            _material.SetFloat("_LineFrequency", ultraSacredFire ? 0.36f : 0.29f);
            _material.SetFloat("_InnerRadius", ultraSacredFire ? 0.19f : 0.235f);
            _material.SetFloat("_InnerFeather", ultraSacredFire ? 0.17f : 0.16f);
            _material.SetFloat("_BlurStrength", ultraSacredFire ? 1.18f : 1.12f);
            _material.SetFloat("_MaskScale", ultraSacredFire ? 1.02f : 1.05f);
            _material.SetFloat("_MaskHardness", ultraSacredFire ? 0.28f : 0.32f);
            _material.SetFloat("_MaskPower", ultraSacredFire ? 1.55f : 1.7f);

        }

        private void OnRenderImage(RenderTexture source, RenderTexture destination)
        {
            if (_material == null || _intensity <= 0f)
            {
                Graphics.Blit(source, destination);
                return;
            }
            Graphics.Blit(source, destination, _material, 0);
        }

        public void Release()
        {
            if (_material != null)
            {
                Destroy(_material);
                _material = null;
            }
            _intensity = 0f;
            _targetIntensity = 0f;
            enabled = false;
        }

        private void OnDestroy()
        {
            Release();
        }

        private static Shader LoadShader()
        {
            if (_shader != null || _loadAttempted)
                return _shader;
            _loadAttempted = true;
            var bundlePath = ResolveBundlePath();
            if (bundlePath == null)
            {
                Debug.LogWarning("[Revline] Speedline shader bundle was not found in assets/gfx: " + BundleName);
                return null;
            }
            try
            {
                _bundle = AssetBundle.LoadFromFile(bundlePath);
                if (_bundle == null)
                    return null;
                _shader = _bundle.LoadAsset<Shader>("assets/revline/shaders/animespeedlines.shader");
                if (_shader == null)
                {
                    var shaders = _bundle.LoadAllAssets<Shader>();
                    for (var index = 0; index < shaders.Length; index++)
                    {
                        if (shaders[index] != null && shaders[index].name == ShaderName)
                        {
                            _shader = shaders[index];
                            break;
                        }
                    }
                }
                if (_shader == null)
                    Debug.LogWarning("[Revline] Speedline shader bundle does not contain " + ShaderName + ".");
            }
            catch (Exception exception)
            {
                Debug.LogWarning("[Revline] Failed to load speedline shader bundle: " + exception.Message);
                _shader = null;
            }
            return _shader;
        }


        private static string ResolveBundlePath()
        {
            var fileNames = new[] { BundleName, BundleName + ".bundle" };
            var directories = new List<string>();
            var assemblyLocation = Assembly.GetExecutingAssembly().Location;
            if (!string.IsNullOrEmpty(assemblyLocation))
            {
                var assemblyDirectory = Path.GetDirectoryName(assemblyLocation);
                if (!string.IsNullOrEmpty(assemblyDirectory))
                    directories.Add(Path.Combine(assemblyDirectory, "assets", "gfx"));
            }

            if (!string.IsNullOrEmpty(Paths.PluginPath))
                directories.Add(Path.Combine(Paths.PluginPath, "assets", "gfx"));

            for (var directoryIndex = 0; directoryIndex < directories.Count; directoryIndex++)
            {
                var directory = directories[directoryIndex];
                if (!Directory.Exists(directory))
                    continue;
                for (var fileIndex = 0; fileIndex < fileNames.Length; fileIndex++)
                {
                    var directPath = Path.Combine(directory, fileNames[fileIndex]);
                    if (File.Exists(directPath))
                        return directPath;
                    var matches = Directory.GetFiles(directory, fileNames[fileIndex], SearchOption.AllDirectories);
                    if (matches.Length > 0)
                        return matches[0];
                }
            }
            return null;

        }

    }

}
