using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Revline.Common
{
    [DefaultExecutionOrder(10000)]
    internal sealed class SelectedKartWheelVisuals : MonoBehaviour
    {
        internal sealed class Binding
        {
            public CarWheel Driver;
            public Transform DriverVisual;
            public Transform Visual;
            public Transform VisualRoot;
            public Vector3 PositionOffset;
            public Quaternion RotationOffset;
            public Transform DriftPivot;
            public float GroundOffset;
        }

        private Binding[] _bindings = new Binding[0];

        private static Transform FindDriftPivot(Transform driverVisual, Transform visualRoot)
        {
            var current = driverVisual != null ? driverVisual.parent : null;
            while (current != null && current != visualRoot)
            {
                if (string.Equals(current.name, "Revline Visual Pivot", StringComparison.Ordinal))
                    return current;
                current = current.parent;
            }
            return null;
        }

        internal void Initialize(List<Binding> bindings)
        {
            _bindings = bindings.ToArray();
        }

        internal void CaptureBaseline()
        {
            foreach (var binding in _bindings)
            {
                if (binding == null || binding.Driver == null || binding.DriverVisual == null || binding.Visual == null || binding.VisualRoot == null)
                    continue;

                var settledDistance = binding.Driver.Grounded ? binding.Driver.CurrentDistance : binding.Driver.RestDistance;
                var settledDriverPosition = binding.Driver.transform.position - ((settledDistance - binding.Driver.MeshRadius) * binding.Driver.transform.up);
                var driverPosition = binding.VisualRoot.InverseTransformPoint(settledDriverPosition);
                var driverRotation = Quaternion.Inverse(binding.VisualRoot.rotation) * binding.DriverVisual.rotation;
                var upLocal = binding.VisualRoot.InverseTransformDirection(binding.Driver.transform.up).normalized;
                var rawOffset = binding.Visual.localPosition - driverPosition;
                binding.PositionOffset = rawOffset - (upLocal * Vector3.Dot(rawOffset, upLocal));
                binding.RotationOffset = Quaternion.Inverse(driverRotation) * binding.Visual.localRotation;
                binding.Driver.VisualRollDirection = Vector3.Dot(binding.DriverVisual.right, binding.Visual.right) < 0f ? -1f : 1f;
                binding.DriftPivot = FindDriftPivot(binding.DriverVisual, binding.VisualRoot);
            }
        }


        private void LateUpdate()
        {
            foreach (var binding in _bindings)
            {
                if (binding == null || binding.Driver == null || binding.DriverVisual == null || binding.Visual == null || binding.VisualRoot == null)
                    continue;

                var driverPosition = binding.VisualRoot.InverseTransformPoint(binding.DriverVisual.position);
                var driverRotation = Quaternion.Inverse(binding.VisualRoot.rotation) * binding.DriverVisual.rotation;
                var driftRotation = binding.DriftPivot != null
                    ? Quaternion.Inverse(binding.VisualRoot.rotation) * binding.DriftPivot.rotation
                    : Quaternion.identity;
                var groundOffsetLocal = binding.VisualRoot.InverseTransformDirection(binding.Driver.transform.up).normalized * binding.GroundOffset;
                binding.Visual.localPosition = driverPosition + (driftRotation * binding.PositionOffset) + groundOffsetLocal;
                binding.Visual.localRotation = driverRotation * binding.RotationOffset;
            }
        }

    }


    public static class RevlineCarFactory
    {
        private sealed class WheelVisualSource
        {
            public Transform Wheel;
            public Transform Visual;
            public Vector3 RootLocalPosition;
            public float RootLocalBottomHeight;
            public float Radius;
        }

        public static GameObject Instantiate(CarEntry visualEntry)
        {
            var canonicalEntry = CarDatabase.CanonicalRevKartEntry;
            if (canonicalEntry == null || canonicalEntry.Prefab == null)
                throw new InvalidOperationException("The canonical RevKart prefab is not available.");

            if (visualEntry == null || visualEntry.Prefab == null || visualEntry == canonicalEntry)
            {
                var directCanonicalInstance = Object.Instantiate(canonicalEntry.Prefab);
                var canonicalCar = directCanonicalInstance.GetComponent<DrivableCar>();
                if (canonicalCar != null)
                    canonicalCar.SelectedKartNetworkId = canonicalEntry.NetworkIdentifier;
                return directCanonicalInstance;
            }

            var canonicalPrefab = canonicalEntry.Prefab;
            var canonicalWasActive = canonicalPrefab.activeSelf;
            canonicalPrefab.SetActive(false);

            GameObject canonicalInstance;
            try
            {
                canonicalInstance = Object.Instantiate(canonicalPrefab);
            }
            finally
            {
                canonicalPrefab.SetActive(canonicalWasActive);
            }

            GameObject visualInstance = null;
            try
            {
                visualInstance = visualEntry.LegacyCarJack
                    ? LegacyCarJackCompatibility.InstantiateConverted(visualEntry.Prefab)
                    : InstantiateInactive(visualEntry.Prefab);

                AttachVisual(canonicalInstance, visualInstance, visualEntry);
                canonicalInstance.SetActive(true);
                return canonicalInstance;
            }
            catch
            {
                if (visualInstance != null)
                    Object.DestroyImmediate(visualInstance);
                Object.DestroyImmediate(canonicalInstance);
                throw;
            }

        }

        private static GameObject InstantiateInactive(GameObject prefab)
        {
            var wasActive = prefab.activeSelf;
            prefab.SetActive(false);
            try
            {
                return Object.Instantiate(prefab);
            }
            finally
            {
                prefab.SetActive(wasActive);
            }
        }

        private static void AttachVisual(GameObject canonicalInstance, GameObject visualInstance, CarEntry visualEntry)
        {
            var canonicalCar = canonicalInstance.GetComponent<DrivableCar>();
            var visualCar = visualInstance.GetComponent<DrivableCar>();
            if (canonicalCar == null || visualCar == null)
                throw new InvalidOperationException($"{visualEntry.Prefab.name} does not contain a compatible Revline car visual.");

            if (canonicalCar.DriverSeat == null)
                canonicalCar.DriverSeat = canonicalInstance.GetComponentInChildren<CarDriverSeat>(true);

            var canonicalWheels = canonicalInstance.GetComponentsInChildren<CarWheel>(true);
            var visualWheels = CaptureWheelVisuals(visualInstance.transform, visualCar);
            var visualRecolorableMaterials = visualInstance
                .GetComponentsInChildren<Revline.Common.WhipRemix.RecolorableCar>(true)
                .Where(recolorable => recolorable != null && recolorable.RecolorableMaterials != null)
                .SelectMany(recolorable => recolorable.RecolorableMaterials)
                .Where(material => material != null)
                .Distinct()
                .ToArray();

            if (visualRecolorableMaterials.Length == 0 && IsRevlineKartBundle(visualEntry))
            {
                visualRecolorableMaterials = visualInstance
                    .GetComponentsInChildren<Renderer>(true)
                    .SelectMany(renderer => renderer.sharedMaterials)
                    .Where(material => material != null && string.Equals(material.name.Replace(" (Instance)", string.Empty), "RevlineKart", StringComparison.OrdinalIgnoreCase))
                    .Distinct()
                    .ToArray();
            }
            var visualDriverSeat = visualCar.DriverSeat != null
                ? visualCar.DriverSeat
                : visualInstance.GetComponentInChildren<CarDriverSeat>(true);
            var visualDriverSeatTransform = visualDriverSeat != null
                ? visualDriverSeat.transform
                : FindNamedTransform(visualInstance.transform, "driverseat");
            var visualScale = visualInstance.transform.localScale;

            foreach (var renderer in canonicalInstance.GetComponentsInChildren<Renderer>(true))
                renderer.enabled = false;

            var detectedExhaustPoints = CarExhaustEffects.FindNamedExhaustPoints(visualInstance.transform).ToArray();
            var customExhaustPoints = CaptureCustomExhaustPoints(visualCar.ExhaustPoints);
            var exhaustPointsDetected = customExhaustPoints.Length == 0;
            if (exhaustPointsDetected)
                customExhaustPoints = detectedExhaustPoints;
            canonicalCar.UseCustomExhaustPoints = true;
            canonicalCar.ExhaustPointsDetected = exhaustPointsDetected;
            canonicalCar.ExhaustPoints = customExhaustPoints;
            canonicalCar.SmokePoints = exhaustPointsDetected ? null : visualCar.SmokePoints;
            canonicalCar.HideExhaustPreviews();
            visualCar.HideExhaustPreviews();
            canonicalCar.ExhaustEffectScale = visualCar.ExhaustEffectScale;
            DisableNativeExhaustParticles(canonicalInstance.transform, null);
            DisableNativeExhaustParticles(visualInstance.transform, customExhaustPoints);
            if (!exhaustPointsDetected)
                DisableNativeExhaustParticles(visualInstance.transform, detectedExhaustPoints);
            canonicalCar.CustomDriverAnimatorController = ResolveDriverAnimatorController(visualDriverSeat, visualDriverSeatTransform, visualInstance);
            if (visualDriverSeat != null && canonicalCar.DriverSeat != null)
                CopyDriverSeatConfiguration(visualDriverSeat, canonicalCar.DriverSeat);
            canonicalCar.InternalName = GetSelectedInternalName(visualEntry, visualCar);
            canonicalCar.SelectedKartNetworkId = visualEntry.NetworkIdentifier;

            visualInstance.name = visualEntry.Prefab.name + " Visual";
            StripNonVisualComponents(visualInstance);

            var visualContainer = new GameObject("Selected Kart Visual");
            visualContainer.transform.SetParent(canonicalInstance.transform, false);
            visualContainer.transform.localPosition = Vector3.zero;
            visualContainer.transform.localRotation = Quaternion.identity;
            visualContainer.transform.localScale = Vector3.one;

            var alignmentOffset = GetVisualAlignmentOffset(canonicalInstance.transform, canonicalWheels, visualWheels, visualScale);

            visualInstance.transform.SetParent(visualContainer.transform, false);
            visualInstance.transform.localPosition = alignmentOffset;
            visualInstance.transform.localRotation = Quaternion.identity;
            visualInstance.transform.localScale = visualScale;

            var canonicalRecolorable = canonicalInstance.GetComponent<Revline.Common.WhipRemix.RecolorableCar>();
            if (visualRecolorableMaterials != null && visualRecolorableMaterials.Length > 0)
            {
                if (canonicalRecolorable == null)
                    canonicalRecolorable = canonicalInstance.AddComponent<Revline.Common.WhipRemix.RecolorableCar>();
                canonicalRecolorable.RecolorableMaterials = visualRecolorableMaterials;
                canonicalRecolorable.RebuildRendererBindings();
            }

            var bindings = CreateWheelBindings(canonicalInstance.transform, canonicalInstance.transform, canonicalWheels, visualWheels, visualScale);
            var wheelVisuals = canonicalInstance.AddComponent<SelectedKartWheelVisuals>();
            wheelVisuals.Initialize(bindings);

            if (visualDriverSeatTransform != null && canonicalCar.DriverSeat != null)
            {
                canonicalCar.DriverSeat.transform.position = visualDriverSeatTransform.position;
                canonicalCar.DriverSeat.transform.rotation = visualDriverSeatTransform.rotation;
                if (canonicalCar.CustomDriverAnimatorController != null)
                    canonicalCar.DriverSeat.controller = canonicalCar.CustomDriverAnimatorController;
            }

            canonicalCar.VisualRoot = visualContainer.transform;
            visualInstance.SetActive(true);

        }

        private static bool IsRevlineKartBundle(CarEntry visualEntry)
        {
            if (visualEntry == null || visualEntry.Bundle == null)
                return false;

            if (visualEntry.Bundle.Bundle != null &&
                string.Equals(visualEntry.Bundle.Bundle.name, "revline", StringComparison.OrdinalIgnoreCase))
                return true;

            var fileName = System.IO.Path.GetFileNameWithoutExtension(visualEntry.Bundle.Path);
            if (string.Equals(fileName, "revline", StringComparison.OrdinalIgnoreCase))
                return true;

            return fileName != null &&
                   fileName.StartsWith("revline(", StringComparison.OrdinalIgnoreCase) &&
                   fileName.EndsWith(")", StringComparison.Ordinal);
        }

        private static RuntimeAnimatorController ResolveDriverAnimatorController(CarDriverSeat visualDriverSeat, Transform visualDriverSeatTransform, GameObject visualInstance)
        {
            if (visualDriverSeat != null && visualDriverSeat.controller != null)
                return visualDriverSeat.controller;

            if (visualDriverSeatTransform != null)
            {
                var seatAnimator = visualDriverSeatTransform.GetComponentInChildren<Animator>(true);
                if (seatAnimator != null && seatAnimator.runtimeAnimatorController != null)
                    return seatAnimator.runtimeAnimatorController;
            }

            if (visualInstance != null)
            {
                foreach (var animator in visualInstance.GetComponentsInChildren<Animator>(true))
                {
                    if (animator == null || animator.runtimeAnimatorController == null)
                        continue;

                    var animatorTransform = animator.transform;
                    if (visualDriverSeatTransform == null || animatorTransform == visualDriverSeatTransform || animatorTransform.IsChildOf(visualDriverSeatTransform))
                        return animator.runtimeAnimatorController;
                }
            }

            return null;
        }

        private static void CopyDriverSeatConfiguration(CarDriverSeat source, CarDriverSeat destination)
        {
            destination.PlayerVisible = source.PlayerVisible;
            destination.controller = source.controller;
            destination.HonkLayerIndex = source.HonkLayerIndex;
            destination.ReverseLayerIndex = source.ReverseLayerIndex;
            destination.ReverseAnimationLerp = source.ReverseAnimationLerp;
            destination.HonkAnimationLerp = source.HonkAnimationLerp;
            destination.SteerAnimationLerp = source.SteerAnimationLerp;
            destination.ShowNewAnimations = source.ShowNewAnimations;
        }

        private static List<WheelVisualSource> CaptureWheelVisuals(Transform visualRoot, DrivableCar visualCar)
        {
            var results = new List<WheelVisualSource>();
            var wheels = visualCar.Wheels;
            if (wheels == null || wheels.Length == 0)
                wheels = visualRoot.GetComponentsInChildren<CarWheel>(true);

            foreach (var wheel in wheels)
            {
                if (wheel == null)
                    continue;

                var visual = wheel.Mesh != null ? wheel.Mesh.transform : FindWheelRendererRoot(wheel.transform);
                if (visual == null)
                    continue;

                results.Add(new WheelVisualSource
                {
                    Wheel = wheel.transform,
                    Visual = visual,
                    RootLocalPosition = visualRoot.InverseTransformPoint(visual.position),
                    RootLocalBottomHeight = GetVisualBottomHeight(visualRoot, visual, wheel.MeshRadius),
                    Radius = GetVisualRadius(visual, wheel.MeshRadius)
                });
            }
            return results;
        }

        private static Transform FindNamedTransform(Transform root, string normalizedName)
        {
            if (root == null)
                return null;
            foreach (var candidate in root.GetComponentsInChildren<Transform>(true))
            {
                if (candidate != null && NormalizeTransformName(candidate.name) == normalizedName)
                    return candidate;
            }
            return null;
        }

        private static string NormalizeTransformName(string value)
        {
            return string.IsNullOrEmpty(value)
                ? string.Empty
                : value.Replace(" ", string.Empty).Replace("_", string.Empty).Replace("-", string.Empty).ToLowerInvariant();
        }

        private static Transform FindWheelRendererRoot(Transform wheel)
        {
            var renderer = wheel.GetComponentInChildren<Renderer>(true);
            return renderer != null ? renderer.transform : null;
        }

        private static float GetVisualRadius(Transform visual, float fallback)
        {
            var renderers = visual.GetComponentsInChildren<Renderer>(true);
            if (renderers.Length == 0)
                return Mathf.Max(0.01f, fallback);

            var bounds = renderers[0].bounds;
            for (var index = 1; index < renderers.Length; index++)
                bounds.Encapsulate(renderers[index].bounds);
            return Mathf.Max(0.01f, Mathf.Min(bounds.extents.y, Mathf.Max(bounds.extents.x, bounds.extents.z)));
        }

        private static float GetVisualBottomHeight(Transform visualRoot, Transform visual, float fallbackRadius)
        {
            var renderers = visual.GetComponentsInChildren<Renderer>(true);
            if (renderers.Length == 0)
                return visualRoot.InverseTransformPoint(visual.position).y - Mathf.Max(0.01f, fallbackRadius);

            var rootUp = visualRoot.up;
            var rootScaleY = Mathf.Abs(visualRoot.lossyScale.y);
            if (rootScaleY < 0.0001f)
                rootScaleY = 1f;

            var bottom = float.MaxValue;
            foreach (var renderer in renderers)
            {
                if (renderer == null)
                    continue;

                var bounds = renderer.bounds;
                var projectedExtent = Mathf.Abs(rootUp.x) * bounds.extents.x +
                                      Mathf.Abs(rootUp.y) * bounds.extents.y +
                                      Mathf.Abs(rootUp.z) * bounds.extents.z;
                var centerHeight = visualRoot.InverseTransformPoint(bounds.center).y;
                bottom = Mathf.Min(bottom, centerHeight - (projectedExtent / rootScaleY));
            }

            return bottom < float.MaxValue ? bottom : visualRoot.InverseTransformPoint(visual.position).y - Mathf.Max(0.01f, fallbackRadius);

        }

        private static Vector3 GetVisualAlignmentOffset(Transform canonicalRoot, CarWheel[] canonicalWheels, List<WheelVisualSource> visualWheels, Vector3 visualScale)
        {
            if (canonicalWheels == null || canonicalWheels.Length == 0 || visualWheels.Count == 0)
                return Vector3.zero;

            var pairs = MatchWheels(canonicalRoot, canonicalWheels, visualWheels, visualScale);
            if (pairs.Count == 0)
                return Vector3.zero;

            var horizontalOffset = Vector3.zero;
            var canonicalGroundHeight = 0f;
            var visualGroundHeight = 0f;
            var verticalScale = Mathf.Abs(visualScale.y);

            foreach (var pair in pairs)
            {
                var canonicalVisual = pair.Key.Mesh != null ? pair.Key.Mesh.transform : pair.Key.transform;
                var canonicalPosition = canonicalRoot.InverseTransformPoint(canonicalVisual.position);
                var visualPosition = Vector3.Scale(pair.Value.RootLocalPosition, visualScale);
                horizontalOffset.x += canonicalPosition.x - visualPosition.x;
                horizontalOffset.z += canonicalPosition.z - visualPosition.z;
                canonicalGroundHeight += canonicalPosition.y - Mathf.Max(0.01f, pair.Key.MeshRadius);
                visualGroundHeight += pair.Value.RootLocalBottomHeight * verticalScale;
            }

            var pairCount = pairs.Count;
            horizontalOffset.x /= pairCount;
            horizontalOffset.z /= pairCount;
            horizontalOffset.y = (canonicalGroundHeight - visualGroundHeight) / pairCount;
            return horizontalOffset;

        }

        private static List<KeyValuePair<CarWheel, WheelVisualSource>> MatchWheels(Transform canonicalRoot, CarWheel[] canonicalWheels, List<WheelVisualSource> visualWheels, Vector3 visualScale)
        {
            var results = new List<KeyValuePair<CarWheel, WheelVisualSource>>();
            var available = new List<WheelVisualSource>(visualWheels);
            var canonicalCenter = Vector3.zero;
            var canonicalCount = 0;
            foreach (var canonicalWheel in canonicalWheels)
            {
                if (canonicalWheel == null)
                    continue;
                canonicalCenter += canonicalRoot.InverseTransformPoint(canonicalWheel.transform.position);
                canonicalCount++;
            }
            if (canonicalCount == 0 || available.Count == 0)
                return results;
            canonicalCenter /= canonicalCount;
            var visualCenter = Vector3.zero;
            foreach (var visualWheel in available)
                visualCenter += Vector3.Scale(visualWheel.RootLocalPosition, visualScale);
            visualCenter /= available.Count;

            foreach (var canonicalWheel in canonicalWheels)
            {
                if (canonicalWheel == null || available.Count == 0)
                    continue;

                var canonicalLocal = canonicalRoot.InverseTransformPoint(canonicalWheel.transform.position) - canonicalCenter;
                for (var index = 0; index < available.Count; index++)
                {
                    var visualLocal = Vector3.Scale(available[index].RootLocalPosition, visualScale) - visualCenter;
                    if (!SameSide(canonicalLocal.x, visualLocal.x) || !SameSide(canonicalLocal.z, visualLocal.z))
                        continue;
                    results.Add(new KeyValuePair<CarWheel, WheelVisualSource>(canonicalWheel, available[index]));
                    available.RemoveAt(index);
                    break;
                }
            }
            return results;
        }

        private static bool SameSide(float first, float second)
        {
            return Mathf.Abs(first) < 0.001f || Mathf.Abs(second) < 0.001f || Mathf.Sign(first) == Mathf.Sign(second);
        }

        private static List<SelectedKartWheelVisuals.Binding> CreateWheelBindings(Transform canonicalRoot, Transform visualRoot, CarWheel[] canonicalWheels, List<WheelVisualSource> visualWheels, Vector3 visualScale)
        {
            var bindings = new List<SelectedKartWheelVisuals.Binding>();
            var verticalScale = Mathf.Abs(visualScale.y);
            foreach (var pair in MatchWheels(canonicalRoot, canonicalWheels, visualWheels, visualScale))
            {
                var driverTransform = pair.Key.Mesh != null ? pair.Key.Mesh.transform : pair.Key.transform;
                var visual = pair.Value.Visual;
                var pivotToBottom = Mathf.Max(0.01f, (pair.Value.RootLocalPosition.y - pair.Value.RootLocalBottomHeight) * verticalScale);
                visual.SetParent(visualRoot, true);
                pair.Key.SkidVisual = visual;
                pair.Key.SkidVisualRadius = pair.Value.Radius;
                bindings.Add(new SelectedKartWheelVisuals.Binding
                {
                    Driver = pair.Key,
                    DriverVisual = driverTransform,
                    Visual = visual,
                    VisualRoot = visualRoot,
                    GroundOffset = pivotToBottom - pair.Value.Radius
                });
            }
            return bindings;
        }

        private static Transform[] CaptureCustomExhaustPoints(Transform[] points)
        {
            if (points == null || points.Length == 0)
                return new Transform[0];

            var results = new List<Transform>();
            foreach (var point in points)
            {
                if (point == null || results.Contains(point))
                    continue;
                results.Add(point);
            }
            return results.ToArray();
        }

        private static void DisableNativeExhaustParticles(Transform root, Transform[] customPoints)
        {
            if (root == null)
                return;

            foreach (var system in root.GetComponentsInChildren<ParticleSystem>(true))
            {
                if (system == null)
                    continue;

                var disable = customPoints == null;
                if (!disable)
                {
                    foreach (var point in customPoints)
                    {
                        if (point != null && (system.transform == point || system.transform.IsChildOf(point)))
                        {
                            disable = true;
                            break;
                        }
                    }
                }

                if (!disable)
                    continue;

                system.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
                var emission = system.emission;
                emission.enabled = false;
                var renderer = system.GetComponent<ParticleSystemRenderer>();
                if (renderer != null)
                    renderer.enabled = false;
            }
        }

        private static string GetSelectedInternalName(CarEntry entry, DrivableCar visualCar)
        {
            if (visualCar != null && !string.IsNullOrWhiteSpace(visualCar.InternalName))
                return visualCar.InternalName;
            return entry != null ? entry.DisplayName : "revline.revkart";
        }


        private static void StripNonVisualComponents(GameObject root)
        {
            foreach (var behaviour in root.GetComponentsInChildren<MonoBehaviour>(true))
            {
                if (behaviour != null)
                    behaviour.enabled = false;
            }

            foreach (var collider in root.GetComponentsInChildren<Collider>(true))
            {
                if (collider != null)
                    collider.enabled = false;
            }

            foreach (var rigidbody in root.GetComponentsInChildren<Rigidbody>(true))
            {
                if (rigidbody == null)
                    continue;
                rigidbody.detectCollisions = false;
                rigidbody.useGravity = false;
                rigidbody.isKinematic = true;
                rigidbody.constraints = RigidbodyConstraints.FreezeAll;
                rigidbody.velocity = Vector3.zero;
                rigidbody.angularVelocity = Vector3.zero;
            }

            foreach (var engineAudio in root.GetComponentsInChildren<EngineAudio>(true))
                Object.DestroyImmediate(engineAudio);
            foreach (var restingAudio in root.GetComponentsInChildren<EngineRestingAudio>(true))
                Object.DestroyImmediate(restingAudio);
            foreach (var tyreAudio in root.GetComponentsInChildren<TyreAudio>(true))
                Object.DestroyImmediate(tyreAudio);
            foreach (var horn in root.GetComponentsInChildren<Horn>(true))
                Object.DestroyImmediate(horn);
            foreach (var scrapeAudio in root.GetComponentsInChildren<ScrapeAudio>(true))
                Object.DestroyImmediate(scrapeAudio);
            foreach (var carAudioSource in root.GetComponentsInChildren<CarAudioSource>(true))
                Object.DestroyImmediate(carAudioSource);
            foreach (var audioLod in root.GetComponentsInChildren<Revline.Common.Runtime.CarAudioLOD>(true))
                Object.DestroyImmediate(audioLod);
            foreach (var oneShotAudio in root.GetComponentsInChildren<OneShotAudioSource>(true))
                Object.DestroyImmediate(oneShotAudio);
            foreach (var audioSource in root.GetComponentsInChildren<AudioSource>(true))
                Object.DestroyImmediate(audioSource);
            foreach (var recolorableCar in root.GetComponentsInChildren<Revline.Common.WhipRemix.RecolorableCar>(true))
                Object.DestroyImmediate(recolorableCar);
            foreach (var car in root.GetComponentsInChildren<DrivableCar>(true))
                Object.DestroyImmediate(car);
            foreach (var wheel in root.GetComponentsInChildren<CarWheel>(true))
                Object.DestroyImmediate(wheel);
            foreach (var seat in root.GetComponentsInChildren<CarDriverSeat>(true))
                Object.DestroyImmediate(seat);
            foreach (var seat in root.GetComponentsInChildren<CarPassengerSeat>(true))
                Object.DestroyImmediate(seat);
            foreach (var exhaustEffects in root.GetComponentsInChildren<CarExhaustEffects>(true))
                Object.DestroyImmediate(exhaustEffects);
            foreach (var skidMarks in root.GetComponentsInChildren<CarSkidMarks>(true))
                Object.DestroyImmediate(skidMarks);
            foreach (var behaviour in root.GetComponentsInChildren<MonoBehaviour>(true))
            {
                if (behaviour != null)
                    Object.DestroyImmediate(behaviour);
            }

            foreach (var joint in root.GetComponentsInChildren<Joint>(true))
                Object.DestroyImmediate(joint);
            foreach (var collider in root.GetComponentsInChildren<Collider>(true))
                Object.DestroyImmediate(collider);
            foreach (var rigidbody in root.GetComponentsInChildren<Rigidbody>(true))
                Object.DestroyImmediate(rigidbody);

        }



    }
}
