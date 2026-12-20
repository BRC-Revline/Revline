using BepInEx;
using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using UnityEngine;

namespace Revline.Plugin.Ghost
{
    internal static class RevlineGhostShaders
    {
        private const string BundleName = "revline-ghostshaders";
        private const string CharacterShaderName = "LD CrewBoom/Character";
        private const string EnvironmentShaderName = "LD CrewBoom/Environment";
        private const string PupsiGhostShaderName = "Revline Ghost/Pupsi BRC Shader - Stepped Gradient";
        private const string FoxGoldGhostShaderName = "Revline Ghost/FoxGold";
        private const string PupsiShaderName = "Pupsi/Pupsi BRC Shader";
        private const string PupsiGradientShaderName = "Pupsi/Pupsi BRC Shader - Stepped Gradient";
        private const string FoxGoldShaderName = "FoxShader/FoxGold";
        private static bool _initialized;

        internal static Shader CharacterShader { get; private set; }
        internal static Shader EnvironmentShader { get; private set; }
        internal static Shader PupsiGhostShader { get; private set; }
        internal static Shader FoxGoldGhostShader { get; private set; }

        internal static void Initialize()
        {
            if (_initialized)
                return;
            _initialized = true;

            var path = ResolveBundlePath();
            if (path == null)
            {
                Debug.LogWarning("[Revline] Ghost shader bundle '" + BundleName + "' was not found in assets/gfx. Ghost translucency will use a reduced-fidelity fallback until it is added.");
                return;
            }

            try
            {
                var bundle = AssetBundle.LoadFromFile(path);
                if (bundle == null)
                {
                    Debug.LogWarning("[Revline] Failed to load ghost shader bundle at " + path + ".");
                    return;
                }

                foreach (var shader in bundle.LoadAllAssets<Shader>())
                {
                    if (shader == null)
                        continue;
                    if (string.Equals(shader.name, CharacterShaderName, StringComparison.OrdinalIgnoreCase))
                        CharacterShader = shader;
                    else if (string.Equals(shader.name, EnvironmentShaderName, StringComparison.OrdinalIgnoreCase))
                        EnvironmentShader = shader;
                    else if (string.Equals(shader.name, PupsiGhostShaderName, StringComparison.OrdinalIgnoreCase))
                        PupsiGhostShader = shader;
                    else if (string.Equals(shader.name, FoxGoldGhostShaderName, StringComparison.OrdinalIgnoreCase))
                        FoxGoldGhostShader = shader;
                }

                if (CharacterShader == null)
                    Debug.LogWarning("[Revline] Ghost shader bundle did not contain '" + CharacterShaderName + "'.");
                if (EnvironmentShader == null)
                    Debug.LogWarning("[Revline] Ghost shader bundle did not contain '" + EnvironmentShaderName + "'.");
                if (PupsiGhostShader == null)
                    Debug.LogWarning("[Revline] Ghost shader bundle did not contain '" + PupsiGhostShaderName + "'.");
                if (FoxGoldGhostShader == null)
                    Debug.LogWarning("[Revline] Ghost shader bundle did not contain '" + FoxGoldGhostShaderName + "'.");
                bundle.Unload(false);
            }
            catch (Exception e)
            {
                Debug.LogError("[Revline] Failed to load ghost shader bundle at " + path + ".\n" + e);
            }
        }

        internal static Shader GetMatchingGhostShader(Material source)
        {
            if (source == null || source.shader == null)
                return null;
            var shaderName = source.shader.name;
            if (string.Equals(shaderName, PupsiGradientShaderName, StringComparison.Ordinal) || string.Equals(shaderName, PupsiShaderName, StringComparison.Ordinal))
                return PupsiGhostShader;
            if (string.Equals(shaderName, FoxGoldShaderName, StringComparison.Ordinal))
                return FoxGoldGhostShader;
            return null;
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
