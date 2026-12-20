using HarmonyLib;
using Reptile;
using System.Collections.Generic;
using System.Reflection;
using Revline.Common;
using UnityEngine;

namespace Revline.Plugin.Patches
{
    [HarmonyPatch(typeof(DrivableCar), "OnTriggerEnter")]
    internal static class DrivableCarPickupPatch
    {
        private static void Postfix(DrivableCar __instance, Collider other)
        {
            if (__instance == null || other == null || __instance.DriverSeat == null || __instance.DriverSeat.Player == null)
                return;

            var pickup = other.GetComponentInParent<Pickup>();
            if (pickup == null || pickup.pickedUp)
                return;

            var amount = 0;
            if (pickup.pickupType == Pickup.PickUpType.BOOST_CHARGE)
                amount = 1;
            else if (pickup.pickupType == Pickup.PickUpType.BOOST_BIG_CHARGE)
                amount = 3;
            else if (pickup.pickupType == Pickup.PickUpType.DYNAMIC_REP)
            {
                var controllerForRep = CarController.Instance;
                if (controllerForRep != null && controllerForRep.CurrentCar == __instance && pickup.CanBePickedUpBy(__instance.DriverSeat.Player))
                    pickup.PickupPickup(__instance.DriverSeat.Player);
                return;
            }
            else
                return;

            var player = __instance.DriverSeat.Player;
            if (!pickup.CanBePickedUpBy(player))
                return;

            var bigBoost = pickup.pickupType == Pickup.PickUpType.BOOST_BIG_CHARGE;

            var pickupWorldPosition = pickup.transform.position;
            var controller = CarController.Instance;
            var remotePickup = controller == null || controller.CurrentCar != __instance;
            if (remotePickup)
                RemoteBoostPickupSfxPatch.Suppress = true;
            try
            {
                pickup.PickupPickup(player);
            }
            finally
            {
                if (remotePickup)
                    RemoteBoostPickupSfxPatch.Suppress = false;
            }

            if (pickup.pickedUp)
            {
                if (controller != null && controller.CurrentCar == __instance && CarController.OnlineRaceActive)
                {
                    RacerPortraitHud.PlayBoostChargePickupAnimation(pickupWorldPosition, bigBoost);
                    if (bigBoost)
                        RacerPortraitHud.AddBigBoostCharges(__instance);
                    else
                        RacerPortraitHud.AddBoostCharges(amount);
                }
            }
        }
    }

    [HarmonyPatch]
    internal static class RemoteBoostPickupSfxPatch
    {
        internal static bool Suppress;

        private static IEnumerable<MethodBase> TargetMethods()
        {
            var methods = AccessTools.GetDeclaredMethods(typeof(AudioManager));
            for (var index = 0; index < methods.Count; index++)
            {
                var method = methods[index];
                var name = method.Name;
                if (name == "PlaySfxGameplay" ||
                    name == "PlaySfxGameplayByindex" ||
                    name == "PlaySfxGameplayPitched" ||
                    name == "PlayOneShotSfx" ||
                    name == "PlayOneShotSfxPitched")
                    yield return method;
            }
        }

        private static bool Prefix()
        {
            return !Suppress;
        }
    }


    [HarmonyPatch(typeof(Pickup), nameof(Pickup.PickupPickup))]
    internal static class BoostChargeRespawnPatch
    {
        private static void Prefix(Pickup __instance)
        {
            if (__instance == null)
                return;
            if (__instance.pickupType == Pickup.PickUpType.BOOST_CHARGE || __instance.pickupType == Pickup.PickUpType.BOOST_BIG_CHARGE)
                __instance.respawnTime = 5f;
        }
    }

    [HarmonyPatch(typeof(Pickup), nameof(Pickup.SetPickupActive))]
    internal static class BoostChargeActivationPatch
    {
        private static bool Prefix(Pickup __instance, bool __0)
        {
            if (!__0)
                return true;

            return !BoostChargeVisibilityManager.ShouldBlockActivation(__instance);
        }
    }


}