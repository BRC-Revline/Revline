using System;
using System.Collections.Generic;
using UnityEngine;

namespace Revline.Common
{
    public sealed partial class CarExhaustEffects
    {
        private void BuildEmitters()
        {
            _car.HideExhaustPreviews();
            var effectRoot = _car.VisualEffectRoot;
            var sourcePoints = FindExhaustPoints(out var authored);
            if (sourcePoints.Count == 0)
            {
                var fallbackPositions = GetFallbackPositions(effectRoot);
                var fallbackRotation = Quaternion.LookRotation(_car.FallbackExhaustDirection, Vector3.up);
                foreach (var position in fallbackPositions)
                    CreateEmitter(effectRoot, position, fallbackRotation, _car.DetectedExhaustFlameOffset, _car.DetectedExhaustSmokeOffset);
                return;
            }

            foreach (var source in sourcePoints)
            {
                var localPosition = effectRoot.InverseTransformPoint(source.position);
                if (!authored)
                {
                    CreateEmitter(effectRoot, localPosition, Quaternion.LookRotation(_car.DetectedExhaustDirection, Vector3.up), _car.DetectedExhaustFlameOffset, _car.DetectedExhaustSmokeOffset);
                    continue;
                }

                var emitter = CreateEmitter(effectRoot, localPosition, Quaternion.Inverse(effectRoot.rotation) * source.rotation, Vector3.zero, Vector3.zero);
                var smokePoint = FindSmokePoint(source);
                if (smokePoint != null && emitter.Smoke != null)
                {
                    emitter.Smoke.transform.SetPositionAndRotation(smokePoint.position, smokePoint.rotation);
                    emitter.SmokeAnchor = emitter.Smoke.transform;
                }
            }
        }

        private Transform FindSmokePoint(Transform exhaustPoint)
        {
            if (_car.SmokePoints == null)
                return null;

            foreach (var point in _car.SmokePoints)
            {
                if (point != null && point.IsChildOf(exhaustPoint))
                    return point;
            }
            return null;
        }

        private List<Transform> FindExhaustPoints(out bool authored)
        {
            var results = new List<Transform>();
            if (_car.ExhaustPoints != null)
            {
                foreach (var point in _car.ExhaustPoints)
                {
                    if (point != null && !results.Contains(point))
                        results.Add(point);
                }
            }
            authored = results.Count > 0 && !_car.ExhaustPointsDetected;
            if (results.Count > 0 || _car.UseCustomExhaustPoints)
                return results;

            results.AddRange(FindNamedExhaustPoints(_car.transform));
            return results;
        }

        internal static List<Transform> FindNamedExhaustPoints(Transform root)
        {
            var results = new List<Transform>();
            foreach (var system in root.GetComponentsInChildren<ParticleSystem>(true))
            {
                if (system.gameObject.name.IndexOf("particle glow slave birth thin trail", StringComparison.OrdinalIgnoreCase) >= 0)
                    AddSeparatedPoint(results, system.transform);
            }

            if (results.Count == 0)
            {
                foreach (var candidate in root.GetComponentsInChildren<Transform>(true))
                {
                    if (results.Count >= 2)
                        break;
                    var name = candidate.name;
                    if (candidate == root || name.StartsWith("Revline Exhaust", StringComparison.Ordinal))
                        continue;
                    if (name.IndexOf("tailpipe", StringComparison.OrdinalIgnoreCase) >= 0 || name.IndexOf("exhaust", StringComparison.OrdinalIgnoreCase) >= 0)
                        AddSeparatedPoint(results, candidate);
                }
            }

            results.Sort((left, right) => root.InverseTransformPoint(left.position).x.CompareTo(root.InverseTransformPoint(right.position).x));
            return results;
        }

        private static void AddSeparatedPoint(List<Transform> results, Transform point)
        {
            foreach (var existing in results)
            {
                if ((existing.position - point.position).sqrMagnitude < 0.01f)
                    return;
            }
            results.Add(point);
        }

        private List<Vector3> GetFallbackPositions(Transform effectRoot)
        {
            var positions = new List<Vector3>();
            var hasWheel = false;
            var minimumX = float.MaxValue;
            var maximumX = float.MinValue;
            var minimumZ = float.MaxValue;
            var averageY = 0f;
            var count = 0;

            if (_car.Wheels != null)
            {
                foreach (var wheel in _car.Wheels)
                {
                    if (wheel == null)
                        continue;
                    var local = effectRoot.InverseTransformPoint(wheel.transform.position);
                    minimumX = Mathf.Min(minimumX, local.x);
                    maximumX = Mathf.Max(maximumX, local.x);
                    minimumZ = Mathf.Min(minimumZ, local.z);
                    averageY += local.y;
                    count++;
                    hasWheel = true;
                }

            }

            if (hasWheel && count > 0)
            {
                averageY /= count;
                var centerX = (minimumX + maximumX) * 0.5f;
                var halfWidth = Mathf.Max(_car.FallbackExhaustMinimumHalfWidth, (maximumX - minimumX) * _car.FallbackExhaustWidthRatio);
                var y = averageY + _car.FallbackExhaustHeightOffset;
                var z = minimumZ + _car.FallbackExhaustRearOffset;
                positions.Add(new Vector3(centerX - halfWidth, y, z));
                positions.Add(new Vector3(centerX + halfWidth, y, z));
                return positions;
            }

            if (_car.FallbackExhaustPositions != null)
                positions.AddRange(_car.FallbackExhaustPositions);
            return positions;
        }

        private ExhaustEmitter CreateEmitter(Transform parent, Vector3 localPosition, Quaternion localRotation, Vector3 flameOffset, Vector3 smokeOffset)
        {
            var anchorObject = new GameObject("Revline Exhaust VFX");
            anchorObject.layer = _car.gameObject.layer;
            var anchor = anchorObject.transform;
            anchor.SetParent(parent, false);
            anchor.localPosition = localPosition;
            anchor.localRotation = localRotation;
            anchor.localScale = Vector3.one;

            var emitter = new ExhaustEmitter { Anchor = anchor, FlameOffset = flameOffset, SmokeAnchor = anchor };
            CreateBrcBoostEffect(emitter);
            CreateBrcSmokeEffect(emitter, smokeOffset);

            _emitters.Add(emitter);
            return emitter;
        }

    }
}
