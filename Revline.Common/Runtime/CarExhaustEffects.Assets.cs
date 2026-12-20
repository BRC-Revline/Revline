#if PLUGIN
using BepInEx;
using Reptile;
#endif
using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using UnityEngine;

namespace Revline.Common
{
    public sealed partial class CarExhaustEffects
    {
        internal static AssetBundle LoadMainBundle()
        {
            if (_mainBundle == null && !_mainBundleLoadAttempted)
            {
                _mainBundleLoadAttempted = true;
                var bundlePath = ResolveMainBundlePath();
                if (bundlePath != null)
                {
                    try
                    {
                        _mainBundle = AssetBundle.LoadFromFile(bundlePath);
                    }
                    catch (Exception exception)
                    {
                        Debug.LogWarning("[Revline] Failed to load main graphics bundle: " + exception.Message);
                    }
                }
                else
                {
                    Debug.LogWarning("[Revline] Main graphics bundle '" + MainBundleName + "' was not found in assets/gfx.");
                }
            }
            return _mainBundle;
        }

        private static bool LoadBrcExhaustTemplates()
        {
            if (LoadMainBundle() == null)
                return false;

            if (_boostEffectTemplate == null)
                _boostEffectTemplate = _mainBundle.LoadAsset<GameObject>(BoostEffectAssetPath);
            if (_dustCloudsTemplate == null)
                _dustCloudsTemplate = _mainBundle.LoadAsset<GameObject>(DustCloudsAssetPath);
            if (_boostRingTemplate == null && !_boostRingLoadAttempted)
            {
                _boostRingLoadAttempted = true;
                _boostRingTemplate = _mainBundle.LoadAsset<GameObject>(BoostRingAssetPath);
            }

            if (_boostEffectTemplate == null || _dustCloudsTemplate == null)
            {
                Debug.LogWarning("[Revline] Main graphics bundle is missing the BRC exhaust prefabs.");
                return false;
            }

            return true;
        }


        private static string ResolveMainBundlePath()
        {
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
                var directPath = Path.Combine(directory, MainBundleName);
                if (File.Exists(directPath))
                    return directPath;
                var matches = Directory.GetFiles(directory, MainBundleName, SearchOption.AllDirectories);
                if (matches.Length > 0)
                    return matches[0];
            }
            return null;
        }


        private static void LoadFireTextures()
        {
            if (_fireTexturesLoadAttempted)
                return;

            _fireTexturesLoadAttempted = true;
            if (_mainBundle == null)
                LoadBrcExhaustTemplates();
            if (_mainBundle == null)
                return;

            for (var index = 0; index < _fireTextures.Length; index++)
                _fireTextures[index] = _mainBundle.LoadAsset<Texture2D>(FireTextureAssetPaths[index]);
        }


    }
}
