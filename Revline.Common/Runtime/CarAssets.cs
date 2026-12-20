using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using UnityEngine;

namespace Revline.Common
{
    public class CarAssets
    {
        public static CarAssets Instance { get; private set; }
        public CarBundle MainBundle;
        public List<CarBundle> Bundles;
        public string MainBundlePath;
        public string AddonBundlePath;
        public string KartsBundlePath;
        public string PluginDirectoryName;
        private HashSet<string> _loadedPaths;
        public CarAssets()
        {
            Bundles = new();
            Instance = this;
        }

        public void UnloadAllBundles()
        {
            foreach(var bundle in Bundles)
            {
                bundle.Bundle.Unload(true);
            }
            Bundles = new();
        }

        // expose main bundle and shared runtime car assets
        public void LoadBundles()
        {
            MainBundle = new CarBundle(MainBundlePath);
            Bundles.Add(MainBundle);
            _loadedPaths = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
            {
                CleanPath(MainBundlePath)
            };
            RefreshKartBundles();
            RefreshDedicatedAddonKartBundles();
            var carBundlePaths = Directory.GetFiles(AddonBundlePath, "*", SearchOption.AllDirectories)
                .Where(IsPluginAddonBundlePath)
                .OrderBy(path => path, StringComparer.OrdinalIgnoreCase);
            foreach(var carBundlePath in carBundlePaths)
            {
                if (IsPathInsidePluginFolder(carBundlePath))
                    continue;
                TryLoadBundle(carBundlePath);
            }
        }

        public int RefreshKartBundles()
        {
            if (string.IsNullOrEmpty(KartsBundlePath))
                return 0;
            if (_loadedPaths == null)
                _loadedPaths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            var previousCount = Bundles.Count;
            Directory.CreateDirectory(KartsBundlePath);
            var kartBundlePaths = Directory.GetFiles(KartsBundlePath, "*", SearchOption.TopDirectoryOnly)
                .Where(IsKartBundlePath)
                .OrderBy(path => path, StringComparer.OrdinalIgnoreCase)
                .ToArray();

            var preferredRevlinePath = kartBundlePaths.FirstOrDefault(path =>
                string.Equals(Path.GetFileName(path), "revline.revbundle", StringComparison.OrdinalIgnoreCase));

            foreach (var kartBundlePath in kartBundlePaths)
            {
                if (preferredRevlinePath != null &&
                    string.Equals(Path.GetFileName(kartBundlePath), "revline.carbundle", StringComparison.OrdinalIgnoreCase))
                    continue;

                var extension = Path.GetExtension(kartBundlePath);
                var isolateCabIdentity = string.Equals(extension, ".carbundle", StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(extension, ".carbundles", StringComparison.OrdinalIgnoreCase);
                TryLoadBundle(kartBundlePath, isolateCabIdentity);
            }

            return Bundles.Count - previousCount;
        }

        public int RefreshDedicatedAddonKartBundles()
        {
            if (string.IsNullOrEmpty(KartsBundlePath))
                return 0;
            if (_loadedPaths == null)
                _loadedPaths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            var documentsPath = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);
            if (string.IsNullOrEmpty(documentsPath))
                return 0;

            var customKartsPath = Path.Combine(documentsPath, "Bomb Rush Cyberfunk Modding", "Revline", "custom-karts");
            Directory.CreateDirectory(customKartsPath);
            var previousCount = Bundles.Count;
            var bundlePaths = Directory.GetFiles(customKartsPath, "*", SearchOption.AllDirectories)
                .Where(IsKartBundlePath)
                .OrderBy(path => path, StringComparer.OrdinalIgnoreCase);

            foreach (var bundlePath in bundlePaths)
                TryLoadBundle(bundlePath);

            return Bundles.Count - previousCount;
        }

        private static bool IsPluginAddonBundlePath(string path)
        {
            var extension = Path.GetExtension(path);
            return string.Equals(extension, ".revbundle", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(extension, ".revbundles", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(extension, ".revlinebundle", StringComparison.OrdinalIgnoreCase);
        }

        private bool IsKartBundlePath(string path)
        {
            var extension = Path.GetExtension(path);
            return string.Equals(extension, ".revbundle", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(extension, ".revbundles", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(extension, ".revlinebundle", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(extension, ".carbundle", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(extension, ".carbundles", StringComparison.OrdinalIgnoreCase);
        }

        private void TryLoadBundle(string path, bool isolateCabIdentity = false)
        {
            var cleanPath = CleanPath(path);
            if (_loadedPaths.Contains(cleanPath))
                return;

            var fileName = Path.GetFileName(path);
            var extension = Path.GetExtension(path);
            var isRevBundle = string.Equals(extension, ".revbundle", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(extension, ".revbundles", StringComparison.OrdinalIgnoreCase);
            var isCarBundle = string.Equals(extension, ".carbundle", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(extension, ".carbundles", StringComparison.OrdinalIgnoreCase);
            var isPrimaryRevlineBundle = string.Equals(fileName, "revline.revbundle", StringComparison.OrdinalIgnoreCase);

            try
            {
                Bundles.Add(new CarBundle(path, isPrimaryRevlineBundle ? false : isolateCabIdentity));
                _loadedPaths.Add(cleanPath);
                return;
            }
            catch (IOException directLoadException)
            {
                if ((isRevBundle || isCarBundle) && !isPrimaryRevlineBundle && !isolateCabIdentity)
                {
                    try
                    {
                        Bundles.Add(new CarBundle(path, true));
                        _loadedPaths.Add(cleanPath);
                        Debug.LogWarning($"Revline Warning: Loaded car bundle \"{path}\" with an isolated CAB identity because Unity reported that the original bundle contents were already loaded.");
                        return;
                    }
                    catch (Exception isolatedLoadException)
                    {
                        Debug.LogError($"Revline Error: Failed to load car bundle \"{path}\" directly or with an isolated CAB identity.\nDirect load exception:\n{directLoadException}\nIsolated load exception:\n{isolatedLoadException}");
                        return;
                    }
                }

                Debug.LogError($"Revline Error: Failed to load car bundle \"{path}\".\nException:\n{directLoadException}");
            }
            catch(Exception e)
            {
                Debug.LogError($"Revline Error: Failed to load car bundle \"{path}\".\nException:\n{e}");
            }
        }

        private bool IsPathInsidePluginFolder(string path)
        {
            if (string.IsNullOrEmpty(PluginDirectoryName)) return false;
            path = CleanPath(path);
            var pluginDirectoryPath = CleanPath(Path.Combine(AddonBundlePath, PluginDirectoryName));
            if (path.StartsWith(pluginDirectoryPath)) return true;
            return false;
        }

        private string CleanPath(string path)
        {
            path = path.Replace('\\', '/').ToLowerInvariant().Trim();
            while (path.EndsWith("/") && path.Length > 1)
                path = path.Substring(0, path.Length - 1);
            return path;
        }
    }
}
