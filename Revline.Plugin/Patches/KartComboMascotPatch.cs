using HarmonyLib;
using Reptile;
using Revline.Common;
using Revline.UnlockedToolbox;
using System.Collections.Generic;
using System.Reflection.Emit;
using UnityEngine;

namespace Revline.Plugin.Patches
{
    [HarmonyPatch]
    internal static class KartComboMascotPatch
    {
        private const int SequenceStartWaitFrames = 30;
        private static DrivableCar _frozenCar;
        private static int _frozenWaitFrames;

        private static bool HasKartCombo(DrivableCar car, Player player)
        {
            return player != null && car != null && car.Driving && car.DriverSeat != null &&
                car.DriverSeat.Player == player && car.TotalPowerSlideBoostCount > 0 && car.ReserveFireActive;
        }

        private static bool IsMascotComboing(Player player)
        {
            if (player.IsComboing())
                return true;

            var controller = CarController.Instance;
            return controller != null && HasKartCombo(controller.CurrentCar, player);
        }

        [HarmonyPatch(typeof(ComboMascotSystem), "ComboMascotDoorUpdate")]
        [HarmonyTranspiler]
        private static IEnumerable<CodeInstruction> ExtendComboCheck(IEnumerable<CodeInstruction> instructions)
        {
            var original = AccessTools.Method(typeof(Player), nameof(Player.IsComboing));
            var replacement = AccessTools.Method(typeof(KartComboMascotPatch), nameof(IsMascotComboing));
            foreach (var instruction in instructions)
            {
                if (instruction.Calls(original))
                {
                    instruction.opcode = OpCodes.Call;
                    instruction.operand = replacement;
                }
                yield return instruction;
            }
        }

        [HarmonyPatch(typeof(DrivableCar), "OnTriggerEnter")]
        [HarmonyPostfix]
        private static void HitMascot(DrivableCar __instance, Collider other)
        {
            var controller = CarController.Instance;
            if (controller == null || controller.CurrentCar != __instance || other == null ||
                __instance.DriverSeat == null || !HasKartCombo(__instance, __instance.DriverSeat.Player))
                return;

            var layer = other.gameObject.layer;
            if (layer != Layers.StreetLife && (layer != Layers.TriggerDetectPlayer || other.name != "KartMascotTrigger"))
                return;

            var mascot = other.GetComponentInParent<ComboMascot>();
            if (mascot == null)
                return;

            var system = mascot.comboMascotSystem;
            if (system == null || system.player == null || system.player != __instance.DriverSeat.Player ||
                system.door1 == null || !system.door1.isActive)
                return;

            if (system.state == ComboMascotSystem.State.STANDBY)
                system.SetState(ComboMascotSystem.State.CHECKING_COMBO);

            if (system.state == ComboMascotSystem.State.CHECKING_COMBO && mascot.state == ComboMascot.State.READY)
            {
                mascot.SetState(ComboMascot.State.HIT);
                __instance.AddBoostPadReserves();
                var player = system.player;
                if (system.IsCheckingComboMascots && HasMascotUI(player))
                {
                    player.currentComboMascotSystem = system;
                    player.UpdateComboMascotScoreUI();
                }
            }
        }

        [HarmonyPatch(typeof(ComboMascot), "OnTriggerEnter")]
        [HarmonyPrefix]
        private static bool GuardNonPlayerTrigger(ComboMascot __instance, Collider __0)
        {
            if (__0 == null)
                return false;
            if (__instance.state != ComboMascot.State.READY)
                return true;
            var layer = __0.gameObject.layer;
            return (layer != Layers.PlayerInteract && layer != Layers.PlayerHitbox) ||
                __0.GetComponentInParent<Player>() != null;
        }

        [HarmonyPatch(typeof(ComboMascotSystem), nameof(ComboMascotSystem.InitSceneObject))]
        [HarmonyPostfix]
        private static void EnableKartTriggers(ComboMascotSystem __instance)
        {
            if (!Physics.GetIgnoreLayerCollision(Layers.Enemies, Layers.StreetLife) ||
                Physics.GetIgnoreLayerCollision(Layers.Enemies, Layers.TriggerDetectPlayer))
                return;

            foreach (var mascot in __instance.comboMascots)
            {
                var source = mascot.GetComponent<SphereCollider>();
                if (source == null || !source.isTrigger || mascot.transform.Find("KartMascotTrigger") != null)
                    continue;

                var trigger = new GameObject("KartMascotTrigger");
                trigger.layer = Layers.TriggerDetectPlayer;
                trigger.transform.SetParent(mascot.transform, false);
                var collider = trigger.AddComponent<SphereCollider>();
                collider.center = source.center;
                collider.radius = source.radius;
                collider.isTrigger = true;
            }
        }


        private static bool HasMascotUI(Player player)
        {
            return player != null && player.ui != null &&
                player.ui.comboMascotIcon != null && player.ui.comboMascotLabel != null;
        }

        [HarmonyPatch(typeof(ComboMascotSystem), "SetState")]
        [HarmonyPostfix]
        private static void FreezeOnComplete(ComboMascotSystem __instance)
        {
            if (__instance.state == ComboMascotSystem.State.DOOR_OPEN)
            {
                if (_frozenCar != null)
                    _frozenCar.ClearReservesAndStop();
                return;
            }

            if (__instance.state != ComboMascotSystem.State.SUCCESS_DECAY || _frozenCar != null)
                return;

            var controller = CarController.Instance;
            var car = controller != null ? controller.CurrentCar : null;
            if (car == null || !car.Driving || car.DriverSeat == null || __instance.player == null ||
                car.DriverSeat.Player != __instance.player)
                return;

            car.SetExternalFreeze(true);
            _frozenCar = car;
            _frozenWaitFrames = 0;

            if (__instance.GetComponent<RevlineKartOnlyMascots>() != null)
                RevlineChallenges.Complete(car, RevlineChallenges.RoboPostReserves);
        }

        [HarmonyPatch(typeof(ComboMascotSystem), "ComboMascotDoorUpdate")]
        [HarmonyPostfix]
        private static void UpdateFrozenCar(ComboMascotSystem __instance)
        {
            if (_frozenCar == null || __instance.state == ComboMascotSystem.State.SUCCESS_DECAY)
                return;

            var controller = CarController.Instance;
            var player = __instance.player;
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

        [HarmonyPatch(typeof(ComboMascotSystem), "SetState")]
        [HarmonyPostfix]
        private static void UpdateCounterOnReset(ComboMascotSystem __instance)
        {
            if (__instance.IsCheckingComboMascots)
                return;

            var player = __instance.player;
            var controller = CarController.Instance;
            var car = controller != null ? controller.CurrentCar : null;
            if (HasMascotUI(player) && player.currentComboMascotSystem == __instance &&
                car != null && car.Driving && car.DriverSeat != null && car.DriverSeat.Player == player)
                player.UpdateComboMascotScoreUI();
        }

        [HarmonyPatch(typeof(ComboMascotSystem), "OnDestroy")]
        [HarmonyPrefix]
        private static void ClearCounterOnDestroy(ComboMascotSystem __instance)
        {
            var player = __instance.player;
            if (!HasMascotUI(player) || player.currentComboMascotSystem != __instance)
                return;

            player.currentComboMascotSystem = null;
            player.ui.comboMascotIcon.gameObject.SetActive(false);
            player.ui.comboMascotLabel.text = string.Empty;
        }
    }
}
