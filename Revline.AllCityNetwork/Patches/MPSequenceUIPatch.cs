using BombRushMP.Plugin;
using HarmonyLib;

namespace Revline.AllCityNetwork.Patches
{
    [HarmonyPatch]
    internal static class MPSequenceUIPatch
    {
        [HarmonyPostfix]
        [HarmonyPatch(typeof(ChatUI), "ShouldDisplay")]
        private static void ChatShouldDisplay_Postfix(ref bool __result)
        {
            if (__result && NetworkController.LocalSequenceIsolated)
                __result = false;
        }

        [HarmonyPostfix]
        [HarmonyPatch(typeof(MPMapController), "ShouldDisplayMap")]
        private static void MapShouldDisplay_Postfix(ref bool __result)
        {
            if (__result && NetworkController.LocalSequenceIsolated)
                __result = false;
        }
    }
}
