using HarmonyLib;
using Reptile;
using Revline.Common;
using System;
using UnityEngine;

namespace Revline.Plugin.Patches
{
    [HarmonyPatch(typeof(DrivableCar), "OnTriggerStay")]
    internal static class KartTalkPatch
    {
        private const int NpcLayer = 19;
        private const int SequenceStartWaitFrames = 30;
        private static NPC _availableNpc;
        private static float _availableTime = float.NegativeInfinity;
        private static NPC _lastCheckedNpc;
        private static bool _lastCheckedIgnored;
        private static DrivableCar _frozenCar;
        private static int _frozenWaitFrames;

        private static void Postfix(DrivableCar __instance, Collider other)
        {
            if (_availableTime == Time.fixedTime || !CarController.CanInteract || other == null || other.gameObject.layer != NpcLayer)
                return;

            var player = GetTalkPlayer(__instance);
            if (player == null)
                return;
            var parent = other.transform.parent;
            if (!other.CompareTag("NPC") && (parent == null || !parent.CompareTag("NPC")))
                return;

            var npc = other.GetComponent<NPC>();
            if (npc == null)
                npc = other.GetComponentInParent<NPC>();
            if (npc == null || IsIgnoredNpc(npc) || npc.activeTempRacerWithDialogue || !npc.CanDoConversationStarter(NPC.ConversationStarter.TALK))
                return;

            npc.lookAtPlayer = 3f;
            player.talkContextAvailable = 10;
            _availableNpc = npc;
            _availableTime = Time.fixedTime;
        }

        internal static bool Update()
        {
            if (_frozenCar != null)
                UpdateFrozenCar();

            if (_availableNpc == null)
                return false;
            if (_availableTime != Time.fixedTime || !CarController.CanInteract)
            {
                _availableNpc = null;
                return false;
            }

            var gameInput = Core.Instance.GameInput;
            if (gameInput == null || !gameInput.GetButtonNew(TRInputId.trick3, 0))
                return false;
            if (TRInputId.trick3 == KartGraffitiPatch.ItemHornInputId && KartGraffitiPatch.SpotAvailable)
                return false;

            var controller = CarController.Instance;
            var car = controller != null ? controller.CurrentCar : null;
            var player = GetTalkPlayer(car);
            if (player == null || CarController.IsPhoneOut() || (CarController.IsChatFocused != null && CarController.IsChatFocused()))
                return false;

            CarController.LocalItemPressTime = Time.unscaledTime;
            var npc = _availableNpc;
            _availableNpc = null;
            bool started;
            player.sprayButtonNew = true;
            try
            {
                started = player.CheckNPCTriggerForConversation(npc);
            }
            finally
            {
                player.sprayButtonNew = false;
            }

            if (started)
            {
                car.SetExternalFreeze(true);
                _frozenCar = car;
                _frozenWaitFrames = 0;
            }
            return true;
        }

        private static void UpdateFrozenCar()
        {
            var controller = CarController.Instance;
            var world = WorldHandler.instance;
            var player = world != null ? world.GetCurrentPlayer() : null;
            if (controller != null && controller.CurrentCar == _frozenCar && player != null)
            {
                if (player.IsBusyWithSequence())
                {
                    _frozenWaitFrames = -1;
                    return;
                }
                if (_frozenWaitFrames >= 0 && ++_frozenWaitFrames < SequenceStartWaitFrames)
                    return;
            }

            _frozenCar.SetExternalFreeze(false);
            _frozenCar = null;
        }

        private static bool IsIgnoredNpc(NPC npc)
        {
            if (npc == _lastCheckedNpc)
                return _lastCheckedIgnored;

            var parent = npc.transform.parent;
            _lastCheckedNpc = npc;
            _lastCheckedIgnored = IsIgnoredName(npc.gameObject.name) || (parent != null && IsIgnoredName(parent.name));
            return _lastCheckedIgnored;
        }

        private static bool IsIgnoredName(string name)
        {
            return name.StartsWith("NPC_Taxi", StringComparison.Ordinal) || name.StartsWith("NPC_MovestyleChanger", StringComparison.Ordinal);
        }

        private static Player GetTalkPlayer(DrivableCar car)
        {
            var controller = CarController.Instance;
            if (car == null || controller == null || controller.CurrentCar != car || !car.Driving || !car.InputEnabled || car.Damaged || car.Respawning || car.DriverSeat == null)
                return null;

            var player = car.DriverSeat.Player;
            if (player == null || player.isAI || player.IsDead() || player.inGraffitiGame || !player.IsNotInCutsceneOrGettingCalled() || !Player.NoMenuOpen())
                return null;
            return player;
        }
    }

    [HarmonyPatch(typeof(Player), nameof(Player.HideForSequence))]
    internal static class KartHideForSequencePatch
    {
        private static bool Prefix(Player __instance)
        {
            var controller = CarController.Instance;
            if (controller == null || controller.CurrentCar == null || __instance.isAI)
                return true;
            var world = WorldHandler.instance;
            return world == null || world.GetCurrentPlayer() != __instance;
        }
    }
}
