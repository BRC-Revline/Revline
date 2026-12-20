using System;
using System.Collections;
using System.Collections.Generic;
using Reptile;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Revline.Common
{
    public partial class DrivableCar
    {

        private const float PortalFadeInDuration = 0.035f;
        private const float PortalFadeOutDuration = 0.065f;
        private const float PortalRetriggerCooldown = 0.15f;

        private static readonly Dictionary<int, Transform> PortalEnds = new Dictionary<int, Transform>();
        private static int _portalSceneSignature = int.MinValue;
        private bool _portalWarpInProgress;
        private float _portalRetriggerUntil;

        private bool TryHandlePortalTrigger(Collider other)
        {
            if (other == null || !InCar || _respawning || _activeTeleportCoroutine != null || _portalWarpInProgress || Time.unscaledTime < _portalRetriggerUntil)
                return false;

            Transform portalStart;
            Transform portalEnd;
            if (!TryResolvePortalStart(other, out portalStart, out portalEnd))
                return false;

            _portalWarpInProgress = true;
            StartCoroutine(RunPortalWarp(portalStart, portalEnd));
            return true;
        }

        private IEnumerator RunPortalWarp(Transform portalStart, Transform portalEnd)
        {
            var localCar = CarController.Instance != null && CarController.Instance.CurrentCar == this;
            if (portalStart != null && portalEnd != null && Rigidbody != null)
                ApplyPortalWarp(portalStart, portalEnd, localCar);

            _portalRetriggerUntil = Time.unscaledTime + PortalRetriggerCooldown;

            if (localCar)
            {
                PlayRevlineSfx("portalwarp");
                yield return FadePortalWhite(0f, 1f, PortalFadeInDuration);
                yield return FadePortalWhite(1f, 0f, PortalFadeOutDuration);
            }

            _portalWarpInProgress = false;

        }

        private void ApplyPortalWarp(Transform portalStart, Transform portalEnd, bool localCar)
        {
            var position = Rigidbody.position;
            var rotation = Rigidbody.rotation;
            var velocity = Rigidbody.velocity;
            var angularVelocity = Rigidbody.angularVelocity;
            var entryPosition = position;

            ApplyPortalTransform(portalStart, portalEnd, ref position, ref rotation, ref velocity, ref angularVelocity);
            var rotationDelta = portalEnd.rotation * Quaternion.Inverse(portalStart.rotation);

            ClearGroundPlatform();
            Rigidbody.position = position;
            Rigidbody.rotation = rotation;
            Rigidbody.velocity = velocity;
            Rigidbody.angularVelocity = angularVelocity;
            transform.SetPositionAndRotation(position, rotation);
            OnPortalWarped?.Invoke(this, entryPosition, position);

            if (localCar && CarCamera.Instance != null && CarCamera.Instance.Target == this)
                CarCamera.Instance.ApplyPortalRotation(rotationDelta);
                
        }

        public static bool TryResolvePortalStart(Collider other, out Transform portalStart, out Transform portalEnd)
        {
            portalStart = null;
            portalEnd = null;
            if (other == null)
                return false;

            int portalIndex;
            var entrance = TrackToolboxLookup.Get(other.transform).PortalEntrance;
            if (entrance != null)
            {
                portalStart = entrance.transform;
                portalIndex = entrance.Index;
            }
            else
            {
                portalStart = FindNamedPortalTransform(other.transform, "PORTALSTART", out portalIndex);
                if (portalStart == null)
                    return false;
            }

            portalEnd = TrackToolboxLookup.FindPortalExit(portalIndex);
            if (portalEnd == null)
                portalEnd = ResolvePortalEnd(portalIndex);
            return portalEnd != null && portalEnd != portalStart;
        }

        public static bool IsPortalTrigger(Collider other)
        {
            if (other == null)
                return false;

            var markers = TrackToolboxLookup.Get(other.transform);
            if (markers.PortalEntrance != null || markers.PortalExit != null)
                return true;

            int portalIndex;
            return FindNamedPortalTransform(other.transform, "PORTALSTART", out portalIndex) != null
                || FindNamedPortalTransform(other.transform, "PORTALEND", out portalIndex) != null;
        }

        public static void ApplyPortalTransform(Transform portalStart, Transform portalEnd, ref Vector3 position, ref Quaternion rotation, ref Vector3 velocity, ref Vector3 angularVelocity)
        {
            var localPosition = portalStart.InverseTransformPoint(position);
            var localRotation = Quaternion.Inverse(portalStart.rotation) * rotation;
            var localVelocity = portalStart.InverseTransformDirection(velocity);
            var localAngularVelocity = portalStart.InverseTransformDirection(angularVelocity);

            position = portalEnd.TransformPoint(localPosition);
            rotation = portalEnd.rotation * localRotation;
            velocity = portalEnd.TransformDirection(localVelocity);
            angularVelocity = portalEnd.TransformDirection(localAngularVelocity);

        }

        public static IEnumerator FadePortalWhite(float fromAlpha, float toAlpha, float duration)
        {
            if (Core.Instance == null || Core.Instance.UIManager == null || Core.Instance.UIManager.effects == null || Core.Instance.UIManager.effects.fullScreenFade == null)
                yield break;

            var fade = Core.Instance.UIManager.effects.fullScreenFade;
            fade.gameObject.SetActive(true);
            var color = Color.white;
            color.a = fromAlpha;
            fade.color = color;

            if (duration > 0f)
            {
                var elapsed = 0f;
                while (elapsed < duration)
                {
                    elapsed += Time.unscaledDeltaTime;
                    color.a = Mathf.Lerp(fromAlpha, toAlpha, Mathf.Clamp01(elapsed / duration));
                    fade.color = color;
                    yield return null;
                }
            }

            color.a = toAlpha;
            fade.color = color;
            if (toAlpha <= 0f)
                fade.gameObject.SetActive(false);
        }

        private static Transform FindNamedPortalTransform(Transform candidate, string prefix, out int portalIndex)
        {
            portalIndex = 0;
            for (var current = candidate; current != null; current = current.parent)
            {
                if (TryParsePortalName(TrackToolboxLookup.NameOf(current), prefix, out portalIndex))
                    return current;
            }
            return null;
        }

        private static Transform ResolvePortalEnd(int portalIndex)
        {
            var sceneSignature = GetPortalSceneSignature();
            if (_portalSceneSignature != sceneSignature)
                RebuildPortalEndCache(sceneSignature);

            Transform portalEnd;
            if (PortalEnds.TryGetValue(portalIndex, out portalEnd) && portalEnd != null)
                return portalEnd;

            RebuildPortalEndCache(sceneSignature);
            PortalEnds.TryGetValue(portalIndex, out portalEnd);
            return portalEnd;
        }

        private static void RebuildPortalEndCache(int sceneSignature)
        {
            PortalEnds.Clear();
            for (var sceneIndex = 0; sceneIndex < SceneManager.sceneCount; sceneIndex++)
            {
                var scene = SceneManager.GetSceneAt(sceneIndex);
                if (!scene.isLoaded)
                    continue;

                var roots = scene.GetRootGameObjects();
                for (var rootIndex = 0; rootIndex < roots.Length; rootIndex++)
                    CachePortalEndsRecursive(roots[rootIndex].transform);
            }
            _portalSceneSignature = sceneSignature;
        }

        private static void CachePortalEndsRecursive(Transform candidate)
        {
            if (candidate == null)
                return;

            int portalIndex;
            if (TryParsePortalName(candidate.name, "PORTALEND", out portalIndex) && !PortalEnds.ContainsKey(portalIndex))
                PortalEnds.Add(portalIndex, candidate);

            for (var childIndex = 0; childIndex < candidate.childCount; childIndex++)
                CachePortalEndsRecursive(candidate.GetChild(childIndex));
        }

        private static bool TryParsePortalName(string name, string prefix, out int portalIndex)
        {
            portalIndex = 0;
            if (string.IsNullOrEmpty(name))
                return false;

            var normalized = name.Trim();
            if (!normalized.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
                return false;

            var suffix = normalized.Substring(prefix.Length);
            if (suffix.Length == 0)
                return false;

            for (var index = 0; index < suffix.Length; index++)
            {
                var character = suffix[index];
                if (character < '0' || character > '9')
                    return false;
                portalIndex = (portalIndex * 10) + (character - '0');
            }

            return portalIndex > 0;
        }


        private static int GetPortalSceneSignature()
        {
            unchecked
            {
                var signature = SceneManager.sceneCount;
                for (var sceneIndex = 0; sceneIndex < SceneManager.sceneCount; sceneIndex++)
                {
                    var scene = SceneManager.GetSceneAt(sceneIndex);
                    signature = signature * 397 ^ scene.handle;
                    signature = signature * 397 ^ (scene.isLoaded ? 1 : 0);
                }
                return signature;
            }
        }



    }

}
