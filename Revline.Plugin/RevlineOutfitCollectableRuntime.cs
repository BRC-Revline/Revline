using Reptile;
using Revline.Common;
using Revline.UnlockedToolbox;
using UnityEngine;

namespace Revline.Plugin
{
    internal sealed class RevlineOutfitCollectableRuntime : MonoBehaviour
    {
        private RevlineOutfitCollectable marker;
        private RevlineOutfitEntry entry;
        private Transform visual;
        private Vector3 visualStart;
        private float radiusSqr;
        private bool shown = true;

        private static bool DeveloperMode => CarController.Config != null && CarController.Config.DeveloperMode;

        internal void Initialize(RevlineOutfitCollectable collectable)
        {
            marker = collectable;
            entry = RevlineOutfitLibrary.GetEntry(collectable.Outfit);
            visual = collectable.Visual != null ? collectable.Visual : (transform.childCount > 0 ? transform.GetChild(0) : null);
            if (visual != null)
                visualStart = visual.localPosition;
            radiusSqr = collectable.PickupRadius * collectable.PickupRadius;
            if (entry == null || !RevlineOutfitLibrary.Available || (!DeveloperMode && RevlineOutfitLibrary.IsCollected(entry)))
            {
                gameObject.SetActive(false);
                return;
            }

        }

        private void Start()
        {
            if (marker.KartOnly)
                SetShown(false);
        }

        private void Update()
        {
            if (entry == null)
                return;

            var controller = CarController.Instance;
            var car = controller != null ? controller.CurrentCar : null;
            if (marker.KartOnly)
            {
                SetShown(car != null);
                if (car == null)
                    return;
            }

            if (visual != null)
            {
                visual.Rotate(0f, marker.SpinSpeed * Time.deltaTime, 0f, Space.World);
                visual.localPosition = visualStart + Vector3.up * (Mathf.Sin(Time.time * marker.BobSpeed) * marker.BobHeight);
            }

            var core = Core.Instance;
            if (core == null || core.IsCorePaused)
                return;

            Vector3 collectorPosition;
            if (!TryGetCollectorPosition(car, out collectorPosition) || (collectorPosition - transform.position).sqrMagnitude > radiusSqr)
                return;

            RevlineOutfitLibrary.Collect(entry);
            gameObject.SetActive(false);
        }

        private static bool TryGetCollectorPosition(DrivableCar car, out Vector3 position)
        {
            if (car != null)
            {
                position = car.transform.position;
                return true;
            }

            var player = WorldHandler.instance != null ? WorldHandler.instance.GetCurrentPlayer() : null;
            if (player != null && player.gameObject.activeInHierarchy)
            {
                position = player.transform.position;
                return true;
            }

            position = default(Vector3);
            return false;
        }

        private void SetShown(bool value)
        {
            if (shown == value)
                return;
            shown = value;
            if (visual != null)
                visual.gameObject.SetActive(value);
        }
    }
}
