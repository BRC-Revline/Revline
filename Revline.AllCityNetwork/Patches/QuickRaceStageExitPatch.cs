using HarmonyLib;
using Reptile;

namespace Revline.AllCityNetwork.Patches
{
    [HarmonyPatch(typeof(StageManager), nameof(StageManager.ExitCurrentStageImmediately))]
    internal static class QuickRaceStageExitPatch
    {
        private static void Prefix()
        {
            QuickRaceManager.Instance?.OnLocalStageExit();
        }
    }
}
