using HarmonyLib;
using Reptile;
using Revline.AllCityNetwork;

namespace Revline.Plugin.Patches
{
    [HarmonyPatch(typeof(UIManager))]
    internal static class RevlineRaceStartPausePatch
    {
        [HarmonyPrefix]
        [HarmonyPatch(nameof(UIManager.ShowPauseMenu))]
        private static bool ShowPauseMenuPrefix()
        {
            return !TimeTrialManager.IsRaceStartInputBlocked && !QuickRaceManager.IsWaitingForArrival && !QuickRaceManager.IsGetReadyShowing;
        }
    }
}
