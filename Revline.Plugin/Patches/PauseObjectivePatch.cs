using HarmonyLib;
using Reptile;
using Revline.Common;

namespace Revline.Plugin.Patches
{
    [HarmonyPatch(typeof(TextMeshProGameTextLocalizer))]
    internal static class PauseObjectivePatch
    {
        [HarmonyPostfix]
        [HarmonyPatch(nameof(TextMeshProGameTextLocalizer.GetObjectiveText))]
        private static void GetObjectiveText_Postfix(ref string __result)
        {
            if (__result != "Hang out.")
                return;

            var carController = CarController.Instance;
            if (carController == null || carController.CurrentCar == null)
                return;

            __result = "Drive fast.";
        }
    }
}
