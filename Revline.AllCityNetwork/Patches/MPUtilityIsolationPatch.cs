using BombRushMP.Plugin;
using HarmonyLib;
using Reptile;

namespace Revline.AllCityNetwork.Patches
{
    [HarmonyPatch(typeof(MPUtility))]
    internal static class MPUtilityIsolationPatch
    {
        [HarmonyPrefix]
        [HarmonyPatch(nameof(MPUtility.PlayAnimationOnMultiplayerPlayer))]
        private static bool PlayAnimationOnMultiplayerPlayer_Prefix(Player player)
        {
            var mpPlayer = MPUtility.GetMuliplayerPlayer(player);
            if (mpPlayer == null) return true;
            if (ClientController.Instance == null || mpPlayer.ClientId == ClientController.Instance.LocalID) return true;
            return !NetworkController.IsPlayerIsolated(mpPlayer.ClientId);
        }
    }
}
