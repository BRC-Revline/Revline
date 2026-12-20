using HarmonyLib;
using Reptile;
using Revline.Common;
using UnityEngine;

namespace Revline.Plugin.Patches
{
    [HarmonyPatch(typeof(DrivableCar), "OnTriggerStay")]
    internal static class KartCameraZonePatch
    {
        private const float LookAtHeight = 1.3f;
        private static readonly CameraBlocker Blocker = new CameraBlocker();
        private static CameraZone _zone;
        private static float _zoneTime = float.NegativeInfinity;
        private static bool _active;

        private static void Postfix(DrivableCar __instance, Collider other)
        {
            if (other == null || !CarController.CanInteract || !other.CompareTag("CameraZone"))
                return;
            var controller = CarController.Instance;
            if (controller == null || controller.CurrentCar != __instance || !__instance.Driving)
                return;

            var zone = other.GetComponentInParent<CameraZone>();
            if (zone == null || zone.onlyOnGrinds)
                return;
            if (_zone != null && _zone != zone && _zoneTime == Time.fixedTime)
                return;

            _zone = zone;
            _zoneTime = Time.fixedTime;
        }

        internal static void Update()
        {
            var controller = CarController.Instance;
            var car = controller != null ? controller.CurrentCar : null;
            var inZone = _zone != null && car != null && CarController.CanInteract && !CarController.KartGraffitiActive && Time.fixedTime - _zoneTime <= Time.fixedDeltaTime * 1.5f;
            if (!inZone)
            {
                if (_active)
                    Deactivate(car != null);
                _zone = null;
                return;
            }

            var gameplayCamera = GameplayCamera.instance;
            if (gameplayCamera == null)
                return;
            if (!_active)
                Activate(gameplayCamera, car);
            else if (gameplayCamera.cameraZone != _zone)
                gameplayCamera.cameraZone = _zone;
        }

        private static void Activate(GameplayCamera gameplayCamera, DrivableCar car)
        {
            var mode = gameplayCamera.cameraMode;
            if (mode != null)
            {
                var cameraTransform = gameplayCamera.transform;
                var cameraPosition = cameraTransform.position;
                var lookAtDistance = Vector3.Distance(cameraPosition, car.transform.position + (Vector3.up * LookAtHeight));
                mode.position = cameraPosition;
                mode.positionFinal = cameraPosition;
                mode.lookAtPos = cameraPosition + (cameraTransform.forward * lookAtDistance);
                mode.targetLookAtY = mode.lookAtPos.y;
            }
            if (mode != null && gameplayCamera.player != null)
            {
                var followMode = new CameraModeDrag();
                followMode.Activate(gameplayCamera.player, mode);
                gameplayCamera.cameraMode = followMode;
            }
            gameplayCamera.cameraModePrev = null;
            gameplayCamera.cameraZone = _zone;
            gameplayCamera.enabled = true;
            if (!CarCamera.Blockers.Contains(Blocker))
                CarCamera.Blockers.Add(Blocker);
            Blocker.Enabled = true;
            _active = true;
        }

        private static void Deactivate(bool stillInCar)
        {
            _active = false;
            Blocker.Enabled = false;
            var gameplayCamera = GameplayCamera.instance;
            if (gameplayCamera == null || !stillInCar)
                return;
            gameplayCamera.cameraZone = null;
            gameplayCamera.enabled = false;
        }

        [HarmonyPatch(typeof(CarCamera), "LateUpdate")]
        internal static class CameraUpdatePatch
        {
            private static void Postfix()
            {
                if (!_active || Core.Instance.IsCorePaused)
                    return;
                var gameplayCamera = GameplayCamera.instance;
                if (gameplayCamera != null)
                    gameplayCamera.UpdateCamera();
            }
        }
    }
}
