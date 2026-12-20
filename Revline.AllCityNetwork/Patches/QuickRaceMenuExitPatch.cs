using HarmonyLib;
using Reptile;

namespace Revline.AllCityNetwork.Patches
{
    [HarmonyPatch(typeof(BaseModule))]
    internal static class QuickRaceMenuExitPatch
    {
        [HarmonyPrefix]
        [HarmonyPatch(nameof(BaseModule.QuitCurrentGameSession))]
        private static void QuitCurrentGameSession_Prefix()
        {
            QuickRaceManager.Instance?.OnLeaveToMenu();
        }

        [HarmonyPrefix]
        [HarmonyPatch(nameof(BaseModule.GoBackToIntro))]
        private static void GoBackToIntro_Prefix()
        {
            QuickRaceManager.Instance?.OnLeaveToMenu();
        }
    }
}
