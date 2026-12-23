#if PLUGIN
using System.Collections.Generic;
using HarmonyLib;
using Reptile;
using UnityEngine;

namespace Revline.Travel.Patches
{
    [HarmonyPatch(typeof(Assets))]
    internal static class RevlineVellaBundlePatch
    {
        private static readonly string[] RequiredBundles = { "common_assets", "city_assets" };
        private static readonly List<string> addedBundles = new List<string>();
        private static AssetBundleCollection vellaCollection;

        private static bool IsPitStop(string sceneName)
        {
            if (string.IsNullOrEmpty(sceneName))
                return false;
            var pitStop = RevlineTaxiPatch.GetPitStopStage();
            return pitStop != Stage.hideout && Utility.SceneNameToStage(sceneName) == pitStop;
        }

        [HarmonyPostfix]
        [HarmonyPatch(nameof(Assets.GetBundleCollectionForScene))]
        private static void GetBundleCollectionForScene(Assets __instance, string sceneName, ref AssetBundleCollection __result)
        {
            if (__result == null || __result.assetBundleNames == null || __instance.availableBundles == null || !IsPitStop(sceneName))
                return;
            List<string> names = null;
            for (var i = 0; i < RequiredBundles.Length; i++)
            {
                var bundleName = RequiredBundles[i];
                if (System.Array.IndexOf(__result.assetBundleNames, bundleName) >= 0)
                    continue;
                if (!addedBundles.Contains(bundleName))
                {
                    if (!__instance.availableBundles.TryGetValue(bundleName, out var bundle) || bundle == null || bundle.IsLoaded)
                        continue;
                    addedBundles.Add(bundleName);
                }
                if (names == null)
                    names = new List<string>(__result.assetBundleNames);
                names.Add(bundleName);
            }
            if (names == null)
                return;
            if (vellaCollection == null)
            {
                vellaCollection = ScriptableObject.CreateInstance<AssetBundleCollection>();
                vellaCollection.hideFlags = HideFlags.DontUnloadUnusedAsset;
            }
            vellaCollection.name = __result.name;
            vellaCollection.assetBundleCollectionName = __result.assetBundleCollectionName;
            vellaCollection.assetBundleNames = names.ToArray();
            __result = vellaCollection;
        }

        [HarmonyPostfix]
        [HarmonyPatch(nameof(Assets.UnloadAssetBundleCollectionForScene))]
        private static void UnloadAssetBundleCollectionForScene(string sceneName)
        {
            if (IsPitStop(sceneName))
                addedBundles.Clear();
        }
    }
}
#endif
