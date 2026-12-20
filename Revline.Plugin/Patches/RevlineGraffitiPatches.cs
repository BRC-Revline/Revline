using HarmonyLib;
using Reptile;
using Reptile.Phone;

namespace Revline.Plugin.Patches
{
    [HarmonyPatch]
    internal static class RevlineGraffitiPatches
    {
        // fix for customgraff plugin conflict
        [HarmonyPostfix]
        [HarmonyPatch(typeof(AppGraffiti), "OnAppInit")]
        private static void OnAppInit_Postfix(AppGraffiti __instance)
        {
            __instance.m_Unlockables = RevlineGraffitiLibrary.GetUnlockables(__instance, __instance.m_Unlockables);
        }

        [HarmonyPrefix]
        [HarmonyPatch(typeof(AUser), nameof(AUser.GetUnlockableSaveDataFor))]
        private static bool GetUnlockableSaveDataFor_Prefix(AUnlockable __0, ref UnlockableSaveData __result)
        {
            var entry = __0 as RevlineGraffitiEntry;
            if (entry == null)
                return true;
            __result = RevlineGraffitiLibrary.GetSaveData(entry);
            return false;
        }

        [HarmonyPrefix]
        [HarmonyPatch(typeof(GraffitiArtInfo), "FindByTitle")]
        private static void FindByTitle_Prefix(GraffitiArtInfo __instance)
        {
            RevlineGraffitiLibrary.Inject(__instance);
        }

        [HarmonyPrefix]
        [HarmonyPatch(typeof(GraffitiArtInfo), "FindBySize")]
        private static void FindBySize_Prefix(GraffitiArtInfo __instance)
        {
            RevlineGraffitiLibrary.Inject(__instance);
        }

        [HarmonyPostfix]
        [HarmonyPatch(typeof(GraffitiArtInfo), "FindBySequence")]
        private static void FindBySequence_Postfix(ref GraffitiArt __result)
        {
            __result = RevlineGraffitiLibrary.GetPreferredArt(__result);
        }

        [HarmonyPostfix]
        [HarmonyPatch(typeof(Pickup), "UnlockPickupUnlockable")]
        private static void UnlockPickupUnlockable_Postfix(AUnlockable __2)
        {
            var entry = __2 as RevlineGraffitiEntry;
            if (entry != null)
                RevlineGraffitiLibrary.Unlock(entry);
        }

        [HarmonyPostfix]
        [HarmonyPatch(typeof(PhoneScrollUnlockableButton), nameof(PhoneScrollUnlockableButton.SetUnread))]
        private static void SetUnread_Postfix(PhoneScrollUnlockableButton __instance, bool __0)
        {
            var entry = __instance.AssignedContent as RevlineGraffitiEntry;
            if (entry != null)
                RevlineGraffitiLibrary.SetSeen(entry, !__0);
        }
    }
}
