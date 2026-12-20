using System.IO;
using UnityEngine;

namespace Revline.Common
{
    public static class RevlineCommonAssets
    {
        private const string BundleName = "revline-common";
        private const string TextureFolder = "assets/revlineplugin/assets/gfx/";
        private static bool _loadAttempted;
        private static AssetBundle _bundle;

        public static Texture2D GetTexture(string fileName)
        {
            if (!_loadAttempted)
            {
                _loadAttempted = true;
                var path = Path.Combine(Path.GetDirectoryName(typeof(RevlineCommonAssets).Assembly.Location), "assets", "gfx", BundleName);
                if (File.Exists(path))
                    _bundle = AssetBundle.LoadFromFile(path);
                if (_bundle == null)
                    Debug.LogWarning("[Revline] Common bundle was not found at " + path + ".");
            }

            return _bundle != null ? _bundle.LoadAsset<Texture2D>(TextureFolder + fileName.ToLowerInvariant()) : null;
        }
    }
}
