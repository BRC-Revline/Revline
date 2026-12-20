using HarmonyLib;
using Reptile;
using Revline.Common;

namespace Revline.Plugin.Patches
{
    [HarmonyPatch(typeof(WantedManager), nameof(WantedManager.CrimePerpetrated))]
    internal static class KartWantedPatch
    {
        private static bool Prefix()
        {
            var controller = CarController.Instance;
            return CarController.Config == null || !CarController.Config.DisableCops || controller == null || (controller.CurrentCar == null && controller.CurrentSeat == null);
        }
    }

    [HarmonyPatch(typeof(CarController), nameof(CarController.EnterCar))]
    internal static class KartWantedClearPatch
    {
        private static void Postfix()
        {
            if (CarController.Config == null || !CarController.Config.DisableCops)
                return;
            var wanted = WantedManager.instance;
            if (wanted != null && wanted.Wanted)
                wanted.StopPlayerWantedStatus(false);
        }
    }
}
