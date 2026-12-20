using Reptile;
using Revline.Common;
using Revline.UnlockedToolbox;
using UnityEngine;

namespace Revline.Plugin
{
    internal sealed class RevlineGraffitiCollectableRuntime : MonoBehaviour
    {
        private RevlineGraffitiCollectable marker;
        private RevlineGraffitiEntry entry;
        private Transform visual;
        private Vector3 visualStart;
        private float radiusSqr;
        private bool shown = true;

        private static bool DeveloperMode => CarController.Config != null && CarController.Config.DeveloperMode;

        internal void Initialize(RevlineGraffitiCollectable collectable)
        {
            marker = collectable;
            entry = RevlineGraffitiLibrary.GetEntry(collectable.Graffiti);
            visual = collectable.Visual != null ? collectable.Visual : (transform.childCount > 0 ? transform.GetChild(0) : null);
            if (visual != null)
                visualStart = visual.localPosition;
            radiusSqr = collectable.PickupRadius * collectable.PickupRadius;
            if (entry == null || (!DeveloperMode && RevlineGraffitiLibrary.IsCollected(entry)))
            {
                gameObject.SetActive(false);
                return;
            }

            var graffitiRenderer = collectable.GraffitiRenderer;
            if (graffitiRenderer == null)
                return;
            switch (entry.Size)
            {
                case GraffitiSize.M:
                    graffitiRenderer.transform.localScale = new Vector3(1f, 1f, 1f);
                    break;
                case GraffitiSize.L:
                    graffitiRenderer.transform.localScale = new Vector3(2f, 1f, 1f);
                    break;
                case GraffitiSize.XL:
                    graffitiRenderer.transform.localScale = new Vector3(2f, 0.5f, 1f);
                    break;
            }
            graffitiRenderer.material.mainTexture = entry.GraffitiTexture;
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

            RevlineGraffitiLibrary.Collect(entry, transform.position);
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
