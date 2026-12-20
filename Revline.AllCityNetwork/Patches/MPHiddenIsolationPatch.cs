using BombRushMP.Common;
using BombRushMP.Common.Packets;
using BombRushMP.Plugin;
using HarmonyLib;
using System.Collections.Generic;
using TMPro;

namespace Revline.AllCityNetwork.Patches
{
    [HarmonyPatch]
    internal static class MPHiddenIsolationPatch
    {
        private static readonly AccessTools.FieldRef<PlayerInListUI, MPPlayer> PlayerInListUIPlayer = AccessTools.FieldRefAccess<PlayerInListUI, MPPlayer>("_player");

        [HarmonyPostfix]
        [HarmonyPatch(typeof(MPPlayer), nameof(MPPlayer.ShouldIgnore))]
        private static void ShouldIgnore_Postfix(MPPlayer __instance, ref bool __result)
        {
            if (!__result && NetworkController.IsPlayerNonexistent(__instance.ClientId))
                __result = true;
        }

        [HarmonyPrefix]
        [HarmonyPatch(typeof(ClientController), "ExecuteGenericEvent")]
        private static bool ExecuteGenericEvent_Prefix(GenericEvents __0, MPPlayer __1)
        {
            if (__1 == null || __0 == GenericEvents.Teleport || __0 == GenericEvents.GraffitiGameOver)
                return true;
            if (NetworkController.IsPlayerNonexistent(__1.ClientId))
                return false;
            return __0 != GenericEvents.Land || !NetworkController.IsPlayerIsolated(__1.ClientId);
        }

        [HarmonyPrefix]
        [HarmonyPatch(typeof(ChatUI), "HandleServerMessage")]
        private static bool HandleServerMessage_Prefix(ServerChat __0)
        {
            return __0 == null || NetworkController.IsHiddenIsolationAuthorAllowed(__0.Author);
        }

        [HarmonyPrefix]
        [HarmonyPatch(typeof(ChatUI), "OnPacketReceived")]
        private static bool ChatUIOnPacketReceived_Prefix(Packet __1)
        {
            return !IsHiddenInvite(__1);
        }

        [HarmonyPrefix]
        [HarmonyPatch(typeof(NotificationController), "OnPacketReceived")]
        private static bool NotificationControllerOnPacketReceived_Prefix(Packet __1)
        {
            return !IsHiddenInvite(__1);
        }

        private static bool IsHiddenInvite(Packet packet)
        {
            var invite = packet as ServerLobbyInvite;
            return invite != null && NetworkController.IsPlayerNonexistent(invite.InviterId);
        }

        [HarmonyPostfix]
        [HarmonyPatch(typeof(PlayerListUI), "UpdatePlayers")]
        private static void UpdatePlayers_Postfix(List<PlayerInListUI> ____playerUIInUse)
        {
            if (!NetworkController.IsHiddenIsolationActive || ____playerUIInUse == null)
                return;
            for (var i = 0; i < ____playerUIInUse.Count; i++)
            {
                var entry = ____playerUIInUse[i];
                if (entry == null)
                    continue;
                var player = PlayerInListUIPlayer(entry);
                if (player != null && NetworkController.IsPlayerNonexistent(player.ClientId))
                    entry.gameObject.SetActive(false);
            }
        }

        [HarmonyPostfix]
        [HarmonyPatch(typeof(MPMapUI), "Update")]
        private static void MPMapUIUpdate_Postfix(TextMeshProUGUI ____personCountLabel, ClientController ____clientController)
        {
            if (!NetworkController.IsHiddenIsolationActive || ____personCountLabel == null || ____clientController == null || !____clientController.Connected)
                return;
            var count = 0;
            foreach (var pair in ____clientController.Players)
            {
                if (!NetworkController.IsPlayerNonexistent(pair.Key))
                    count++;
            }
            ____personCountLabel.text = count.ToString();
        }
    }
}
