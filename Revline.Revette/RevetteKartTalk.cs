using CommonAPI;
using Reptile;
using Revline.Common;
using UnityEngine;

namespace Revline.Revette
{
    internal sealed class RevetteKartTalk : MonoBehaviour
    {
        private EventDrivenInteractable interactable;
        private float availableTime = float.NegativeInfinity;

        internal void Initialize(EventDrivenInteractable target)
        {
            interactable = target;
        }

        private void OnTriggerStay(Collider other)
        {
            if (availableTime == Time.fixedTime || !CarController.CanInteract || other == null)
                return;
            var player = GetKartPlayer(out var car);
            if (player == null || other.attachedRigidbody != car.Rigidbody || !interactable.Test(player))
                return;
            player.talkContextAvailable = 10;
            availableTime = Time.fixedTime;
        }

        private void Update()
        {
            if (availableTime != Time.fixedTime || !CarController.CanInteract)
                return;
            var gameInput = Core.Instance != null ? Core.Instance.GameInput : null;
            if (gameInput == null || !gameInput.GetButtonNew(TRInputId.trick3, 0))
                return;
            var player = GetKartPlayer(out var car);
            if (player == null || CarController.IsPhoneOut() || (CarController.IsChatFocused != null && CarController.IsChatFocused()))
                return;
            availableTime = float.NegativeInfinity;
            CarController.LocalItemPressTime = Time.unscaledTime;
            RevetteManager.HoldKart(car);
            interactable.Interact(player);
        }

        internal static Player GetKartPlayer(out DrivableCar car)
        {
            var controller = CarController.Instance;
            car = controller != null ? controller.CurrentCar : null;
            if (car == null || !car.Driving || !car.InputEnabled || car.Damaged || car.Respawning || car.DriverSeat == null)
                return null;
            var player = car.DriverSeat.Player;
            if (player == null || player.isAI || player.IsDead() || player.inGraffitiGame || !player.IsNotInCutsceneOrGettingCalled() || !Player.NoMenuOpen())
                return null;
            return player;
        }
    }
}
