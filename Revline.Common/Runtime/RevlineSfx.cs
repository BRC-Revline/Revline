using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace Revline.Common
{
    public static class RevlineSfx
    {
        private static readonly Dictionary<string, AudioClip> Clips = new Dictionary<string, AudioClip>(StringComparer.OrdinalIgnoreCase);
        private static AssetBundle _bundle;

        public static void Load(string bundlePath)
        {
            if (_bundle != null)
                return;
            if (!File.Exists(bundlePath))
            {
                Debug.LogWarning("[Revline] Audio bundle was not found at " + bundlePath + ".");
                return;
            }

            _bundle = AssetBundle.LoadFromFile(bundlePath);
            if (_bundle == null)
            {
                Debug.LogWarning("[Revline] Failed to load audio bundle at " + bundlePath + ".");
                return;
            }

            foreach (var clip in _bundle.LoadAllAssets<AudioClip>())
            {
                clip.hideFlags = HideFlags.DontUnloadUnusedAsset;
                Clips[clip.name] = clip;
            }
        }

        public static AudioClip Get(string name)
        {
            AudioClip clip;
            return Clips.TryGetValue(name, out clip) ? clip : null;
        }
    }
}
