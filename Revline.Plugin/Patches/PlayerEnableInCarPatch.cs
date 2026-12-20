using HarmonyLib;
using Reptile;
using Revline.Common;

namespace Revline.Plugin.Patches
{
    [HarmonyPatch(typeof(Player), nameof(Player.EnablePlayer))]
    internal static class PlayerEnableInCarPatch
    {
        private static bool Prefix(Player __instance)
        {
            var controller = CarController.Instance;
            if (controller == null || controller.CurrentCar == null)
                return true;
            var world = WorldHandler.instance;
            return world == null || world.GetCurrentPlayer() != __instance;
        }
    }
}
