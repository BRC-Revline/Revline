using System.Reflection;
using BepInEx.Bootstrap;
using HarmonyLib;

namespace Revline.Plugin.Patches
{
    // just overwrite so rev always wins lol
    [HarmonyPatch]
    internal static class RevlineCustomGraffitiPatch
    {
        private const string CustomGraffitiGuid = "dance.tari.bombrushcyberfunk.customgraffiti";

        private static bool Prepare()
        {
            return Chainloader.PluginInfos.TryGetValue(CustomGraffitiGuid, out var info) && info.Instance != null;
        }

        private static MethodBase TargetMethod()
        {
            return AccessTools.Method(Chainloader.PluginInfos[CustomGraffitiGuid].Instance.GetType(), "Initialize");
        }

        private static void Postfix(object __instance)
        {
            RevlineGraffitiLibrary.RemoveCustomGraffitiConflicts(__instance.GetType());
        }
    }
}
