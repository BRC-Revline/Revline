using HarmonyLib;
using Reptile;
using Revline.Common;
using UnityEngine;

namespace Revline.Plugin.Patches
{
    [HarmonyPatch(typeof(DrivableCar), "OnTriggerStay")]
    internal static class KartGraffitiPatch
    {
        private const float SprayStartDelay = 0.10f;
        private static GraffitiSpot _availableSpot;
        private static float _availableTime = float.NegativeInfinity;
        private static GraffitiSpot _pendingSpot;
        private static float _pendingStartTime;
        private static CarSeat _hiddenSeat;
        private static CarDriverSeat _shakeSeat;

        internal static bool SpotAvailable => _availableSpot != null && _availableTime == Time.fixedTime;

        internal static int ItemHornInputId => PlayerData.GetControlInput(RevlineControl.HornItem);

        private static void Postfix(DrivableCar __instance, Collider other)
        {
            if (_availableTime == Time.fixedTime || !CarController.CanInteract || other == null)
                return;

            var player = GetSprayPlayer(__instance);
            if (player == null || IsSprayBlocked(__instance) || !other.CompareTag("GraffitiSpot"))
                return;

            var spot = other.GetComponent<GraffitiSpot>();
            if (spot == null || !spot.CanDoGraffiti(player))
                return;

            _availableSpot = spot;
            _availableTime = Time.fixedTime;
            player.graffitiContextAvailable = 10;
        }

        internal static void Update()
        {
            var core = Core.Instance;
            if (core == null)
                return;
            if (_pendingSpot != null)
            {
                if (Time.unscaledTime >= _pendingStartTime && !core.IsCorePaused)
                    StartPendingGraffiti();
                return;
            }

            if (_availableSpot != null && _availableTime != Time.fixedTime)
                _availableSpot = null;
            if (_shakeSeat != null)
            {
                UpdateSprayShake(core);
                return;
            }
            if (!CarController.CanInteract)
                return;

            var gameInput = core.GameInput;
            if (gameInput == null || !gameInput.GetButtonNew(ItemHornInputId, 0))
                return;

            var controller = CarController.Instance;
            var car = controller != null ? controller.CurrentCar : null;
            var player = GetSprayPlayer(car);
            if (player == null || CarController.IsPhoneOut() || (CarController.IsChatFocused != null && CarController.IsChatFocused()))
                return;

            CarController.LocalItemPressTime = Time.unscaledTime;
            if (IsSprayBlocked(car) || (ItemHornInputId == TRInputId.trick3 && player.talkContextAvailable > 0 && _availableSpot == null))
                return;
            if (_availableSpot == null)
            {
                _shakeSeat = car.DriverSeat;
                _shakeSeat.SetSprayShakeAnimation(true);
                return;
            }

            PlaySprayUse(car);
            _pendingSpot = _availableSpot;
            _pendingStartTime = Time.unscaledTime + SprayStartDelay;
            _availableSpot = null;
        }

        private static void UpdateSprayShake(Core core)
        {
            var seat = _shakeSeat;
            var gameInput = core.GameInput;
            var controller = CarController.Instance;
            var car = controller != null ? controller.CurrentCar : null;
            var player = GetSprayPlayer(car);
            var valid = player != null && car.DriverSeat == seat && !core.IsCorePaused && !IsSprayBlocked(car) && CarController.CanInteract && !CarController.IsPhoneOut() && (CarController.IsChatFocused == null || !CarController.IsChatFocused());
            if (valid && gameInput != null && gameInput.GetButtonHeld(ItemHornInputId, 0))
                return;

            _shakeSeat = null;
            if (seat != null)
                seat.SetSprayShakeAnimation(false);
            if (valid)
                PlaySprayUse(car);
        }

        private static void PlaySprayUse(DrivableCar car)
        {
            if (car.DriverSeat.SprayUseAnimationActive)
                return;
            car.DriverSeat.PlaySprayUseAnimation();
            car.DriverSeat.PlaySprayUseSfx();
            car.NotifySprayUse();
        }

        private static void StartPendingGraffiti()
        {
            var spot = _pendingSpot;
            _pendingSpot = null;
            var controller = CarController.Instance;
            var car = controller != null ? controller.CurrentCar : null;
            var player = GetSprayPlayer(car);
            if (spot == null || player == null || IsSprayBlocked(car) || !CarController.CanInteract || CarController.IsPhoneOut() || !spot.CanDoGraffiti(player))
                return;

            CarController.KartGraffitiActive = true;
            _hiddenSeat = car.DriverSeat;
            _hiddenSeat.SetVisualHidden(true);
            player.StartGraffitiMode(spot);
            if (!player.inGraffitiGame)
                EndKartGraffiti();
        }

        private static bool IsSprayBlocked(DrivableCar car)
        {
            return car.Damaged || car.Respawning;
        }

        internal static void EndKartGraffiti()
        {
            CarController.KartGraffitiActive = false;
            if (_hiddenSeat != null)
                _hiddenSeat.SetVisualHidden(false);
            _hiddenSeat = null;
        }

        private static Player GetSprayPlayer(DrivableCar car)
        {
            var controller = CarController.Instance;
            if (car == null || controller == null || controller.CurrentCar != car || !car.Driving || !car.InputEnabled || car.DriverSeat == null)
                return null;

            var player = car.DriverSeat.Player;
            if (player == null || player.inGraffitiGame || player.IsBusyWithSequence())
                return null;
            return player;
        }
    }

    [HarmonyPatch(typeof(Player), nameof(Player.EndGraffitiMode))]
    internal static class KartGraffitiEndPatch
    {
        private static void Postfix(Player __instance)
        {
            KartGraffitiPatch.EndKartGraffiti();
            var controller = CarController.Instance;
            if (controller == null || controller.CurrentCar == null || __instance.isAI)
                return;

            __instance.LandCombo();
            __instance.gameObject.SetActive(false);
        }
    }

    [HarmonyPatch(typeof(Player), nameof(Player.ContextIconsUpdate))]
    internal static class KartGraffitiContextPatch
    {
        private static void Postfix(Player __instance)
        {
            if ((__instance.graffitiContextAvailable <= 0 && __instance.talkContextAvailable <= 0) || !CarController.CanInteract || __instance.isAI)
                return;
            var controller = CarController.Instance;
            if (controller == null || controller.CurrentCar == null)
                return;
            __instance.ui.contextLabelUiButtonGlyphComponent.SetButtonTextGlyph(__instance.graffitiContextAvailable > 0 ? KartGraffitiPatch.ItemHornInputId : TRInputId.trick3);
        }
    }

    [HarmonyPatch(typeof(GraffitiGame), nameof(GraffitiGame.InitVisual))]
    internal static class KartGraffitiVisualPatch
    {
        private static void Postfix(GraffitiGame __instance)
        {
            if (CarController.KartGraffitiActive && __instance.characterPuppet != null)
                __instance.characterPuppet.SetBoostpackEffect(BoostpackEffectMode.OFF);
        }
    }

    [HarmonyPatch(typeof(GraffitiGame), "Update")]
    internal static class KartGraffitiCancelPatch
    {
        private static void Postfix(GraffitiGame __instance)
        {
            if (!CarController.KartGraffitiActive || __instance.state != GraffitiGame.GraffitiGameState.MAIN_STATE || __instance.baseModule.IsInGamePaused)
                return;
            if (CarController.GetBrakeButtonDown())
                __instance.CancelGame();
        }
    }

    [HarmonyPatch(typeof(GraffitiGame), "TargetingUpdate")]
    internal static class KartGraffitiDPadPatch
    {
        private static void Prefix(GraffitiGame __instance)
        {
            if (!CarController.KartGraffitiActive || __instance.mouseWasUsed)
                return;
            var dPad = CarController.GetGamepadDPad();
            if (dPad != Vector2.zero)
                __instance.aim = Vector3.ClampMagnitude(__instance.aim + (Vector3)dPad, 1f);
        }
    }

    [HarmonyPatch(typeof(DynamicRepPickup), nameof(DynamicRepPickup.UpdatePickup))]
    internal static class KartRepPickupHomingPatch
    {
        private const float KartRepAcceleration = 50f;

        private static void Postfix(DynamicRepPickup __instance)
        {
            var controller = CarController.Instance;
            var car = controller != null ? controller.CurrentCar : null;
            if (car == null || car.Rigidbody == null || __instance.timer <= 0.6f)
                return;

            // TEMP
            var targetSpeed = Mathf.Max(ItemMissile.GetTravelSpeed(car), car.Rigidbody.velocity.magnitude + 5f);
            if (__instance.targetSpeed < targetSpeed)
                __instance.targetSpeed = targetSpeed;
            if (__instance.acc < KartRepAcceleration)
                __instance.acc = KartRepAcceleration;
        }
    }

    [HarmonyPatch(typeof(GraffitiSpot), "ToggleMarker")]
    internal static class GraffitiMarkerPatch
    {
        private static void Prefix(ref bool __0)
        {
            if (GraffitiVisibilityManager.MarkersHidden)
                __0 = false;
        }
    }
}
