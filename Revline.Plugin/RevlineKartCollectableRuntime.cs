using System;
using Reptile;
using Revline.Common;
using Revline.UnlockedToolbox;
using UnityEngine;

namespace Revline.Plugin
{
    internal sealed class RevlineKartCollectableRuntime : MonoBehaviour
    {
        private const string PreviewName = "KartPreview";
        private RevlineKartCollectable marker;
        private bool valid;
        private Transform visual;
        private Vector3 visualStart;
        private float radiusSqr;
        private bool shown = true;

        private static bool DeveloperMode => CarController.Config != null && CarController.Config.DeveloperMode;

        internal void Initialize(RevlineKartCollectable collectable)
        {
            marker = collectable;
            visual = collectable.Visual != null ? collectable.Visual : (transform.childCount > 0 ? transform.GetChild(0) : null);
            if (visual != null)
                visualStart = visual.localPosition;
            radiusSqr = collectable.PickupRadius * collectable.PickupRadius;
            var entry = RevlineKartLibrary.GetEntry(collectable.Kart);
            if (entry == null || (!DeveloperMode && RevlineKartLibrary.IsCollected(collectable.Kart)))
            {
                gameObject.SetActive(false);
                return;
            }

            valid = true;
            SpawnKart(entry, collectable.KartAnchor != null ? collectable.KartAnchor : visual);
        }

        private static void SpawnKart(CarEntry entry, Transform anchor)
        {
            if (anchor == null)
                return;
            var leftover = anchor.Find(PreviewName);
            if (leftover != null)
                Destroy(leftover.gameObject);

            var prefab = entry.Prefab;
            var wasActive = prefab.activeSelf;
            prefab.SetActive(false);
            GameObject kart;
            try
            {
                kart = Instantiate(prefab, anchor, false);
            }
            finally
            {
                prefab.SetActive(wasActive);
            }
            kart.name = PreviewName;
            kart.transform.localPosition = Vector3.zero;
            kart.transform.localRotation = Quaternion.identity;
            foreach (var behaviour in kart.GetComponentsInChildren<MonoBehaviour>(true))
            {
                if (behaviour.GetType().Name == "RecolorableCar")
                    DestroyImmediate(behaviour);
            }
            foreach (var behaviour in kart.GetComponentsInChildren<MonoBehaviour>(true))
                DestroyImmediate(behaviour);
            foreach (var collider in kart.GetComponentsInChildren<Collider>(true))
                DestroyImmediate(collider);
            foreach (var body in kart.GetComponentsInChildren<Rigidbody>(true))
                DestroyImmediate(body);
            foreach (var audio in kart.GetComponentsInChildren<AudioSource>(true))
                DestroyImmediate(audio);
            foreach (var animator in kart.GetComponentsInChildren<Animator>(true))
                DestroyImmediate(animator);
            foreach (var child in kart.GetComponentsInChildren<Transform>(true))
            {
                if (string.Equals(child.gameObject.name, "Revline BRC Boost Flame", StringComparison.OrdinalIgnoreCase))
                    child.gameObject.SetActive(false);
            }
            foreach (var renderer in kart.GetComponentsInChildren<Renderer>(true))
            {
                if (string.Equals(renderer.gameObject.name, "boostMesh", StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(renderer.gameObject.name, "sparkMesh", StringComparison.OrdinalIgnoreCase))
                    renderer.enabled = false;
            }
            kart.SetActive(true);
        }

        private void Start()
        {
            if (valid && marker.KartOnly)
                SetShown(false);
        }

        private void Update()
        {
            if (!valid)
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

            RevlineKartLibrary.Collect(marker.Kart);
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
