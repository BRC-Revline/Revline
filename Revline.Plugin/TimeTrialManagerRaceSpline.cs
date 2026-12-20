using Revline.Common;
using Revline.AllCityNetwork;
using Revline.Common.WhipRemix;
using Revline.Plugin.Ghost;
using Reptile;
using System;
using System.Collections.Generic;
using System.Linq;
using System.IO;
using UnityEngine;
using UnityEngine.UI;
using TMPro;
using HarmonyLib;

namespace Revline.Plugin
{
    internal sealed partial class TimeTrialManager : MonoBehaviour
    {

        private sealed class RaceSplineRoute
        {
            public readonly List<Vector3> Samples = new List<Vector3>();
            public readonly List<float> Progress = new List<float>();
            public readonly List<Vector3> Controls = new List<Vector3>();
            public readonly List<string> ControlNames = new List<string>();
            public bool Closed = true;
            public bool Baked;
            public float LengthMeters;
        }
        private int _raceSplineSceneSignature = int.MinValue;

        private void RegisterRaceSpline()
        {
            _currentRaceSplineRouteIndex = -1;
            _deathPlanePlacementResetPending = false;
            _deathPlaneRespawnObserved = false;
            var sceneSignature = GetActivationSceneSignature();
            if (_raceSplineSceneSignature == sceneSignature)
                return;
            _raceSplineSceneSignature = sceneSignature;
            _raceSplineRoutes.Clear();
            _raceSplineLapLengthMeters = 0f;
            _hasAuthoredRaceSpline = false;

            if (TryRegisterBakedRaceSplines())
            {
                _hasAuthoredRaceSpline = true;
                SetRaceSplineLapLength();
                return;
            }

            var explicitPoints = new SortedDictionary<int, Dictionary<string, Transform>>();
            var branchNames = new SortedSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var transform in FindObjectsOfType<Transform>())
            {
                if (!TryParseRaceSplinePoint(transform.name, out var index, out var branch))
                    continue;
                if (!explicitPoints.TryGetValue(index, out var pointsAtIndex))
                {
                    pointsAtIndex = new Dictionary<string, Transform>(StringComparer.OrdinalIgnoreCase);
                    explicitPoints.Add(index, pointsAtIndex);
                }
                if (!pointsAtIndex.ContainsKey(branch))
                    pointsAtIndex.Add(branch, transform);
                if (!string.IsNullOrEmpty(branch))
                    branchNames.Add(branch);
            }

            if (explicitPoints.Count >= 2)
            {
                var loopSpan = explicitPoints.Keys.Max() + 1;
                if (branchNames.Count == 0)
                    TryBuildRaceSplineRoute(explicitPoints, string.Empty, loopSpan);
                else
                {
                    foreach (var branch in branchNames)
                        TryBuildRaceSplineRoute(explicitPoints, branch, loopSpan);
                }
            }

            if (_raceSplineRoutes.Count > 0)
            {
                _hasAuthoredRaceSpline = true;
                SetRaceSplineLapLength();
                return;
            }

            var fallbackControls = new List<Vector3>();
            var fallbackIndexes = new List<int>();
            for (var i = 0; i < _checkpointColliders.Count; i++)
            {
                fallbackControls.Add(_checkpointColliders[i].bounds.center);
                fallbackIndexes.Add(i);
            }
            if (fallbackControls.Count >= 2)
                _raceSplineRoutes.Add(BuildRaceSplineRoute(fallbackControls, null, fallbackIndexes, fallbackControls.Count));
            SetRaceSplineLapLength();
        }

        private List<Vector3> GetCpuRacePath()
        {
            return _active && _raceSplineRoutes.Count > 0 ? _raceSplineRoutes[0].Samples : null;
        }

        private void SetRaceSplineLapLength()
        {
            _raceSplineLapLengthMeters = 0f;
            for (var i = 0; i < _raceSplineRoutes.Count; i++)
            {
                var route = _raceSplineRoutes[i];
                if (!route.Closed || route.LengthMeters <= 0.0001f)
                    continue;
                _raceSplineLapLengthMeters = route.LengthMeters;
                return;
            }
        }

        private bool TryRegisterBakedRaceSplines()
        {
            var root = Resources.FindObjectsOfTypeAll<Transform>()
                .FirstOrDefault(transform => transform != null && transform.gameObject != null
                    && transform.gameObject.scene.IsValid() && transform.gameObject.scene.isLoaded
                    && string.Equals(transform.gameObject.name, "RevlineRaceSplineBake", StringComparison.Ordinal));
            if (root == null)
                return false;

            Transform main = null;
            var branches = new List<Tuple<Transform, string, int, int>>();
            for (var i = 0; i < root.childCount; i++)
            {
                var route = root.GetChild(i);
                if (IsBakedMainRaceSplineName(route.name))
                {
                    if (main == null)
                        main = route;
                    continue;
                }
                if (TryParseBakedBranchSplineName(route.name, out var branch, out var startIndex, out var endIndex))
                    branches.Add(Tuple.Create(route, branch, startIndex, endIndex));
            }

            if (main == null || !TryBuildBakedMainRoute(main, out var mainRoute, out var anchorProgress))
                return false;

            _raceSplineRoutes.Add(mainRoute);
            foreach (var branch in branches)
            {
                if (!anchorProgress.TryGetValue(branch.Item3, out var startProgress) || !anchorProgress.TryGetValue(branch.Item4, out var endProgress))
                    continue;
                var route = BuildBakedBranchRoute(branch.Item1, startProgress, endProgress);
                if (route != null && route.Samples.Count >= 2)
                    _raceSplineRoutes.Add(route);
            }

            return true;
        }

        private static bool TryBuildBakedMainRoute(Transform routeTransform, out RaceSplineRoute route, out Dictionary<int, float> anchorProgress)
        {
            route = null;
            anchorProgress = new Dictionary<int, float>();
            if (!TryReadBakedRoute(routeTransform, out var samples, out var controls, out var controlNames, out var closed))
                return false;

            route = new RaceSplineRoute();
            route.Closed = closed;
            route.Baked = true;
            route.Samples.AddRange(samples);
            route.Controls.AddRange(controls);
            route.ControlNames.AddRange(controlNames);

            var cumulative = new float[samples.Count];
            for (var i = 1; i < samples.Count; i++)
                cumulative[i] = cumulative[i - 1] + Vector3.Distance(samples[i - 1], samples[i]);
            var totalLength = cumulative[cumulative.Length - 1];
            if (closed)
                totalLength += Vector3.Distance(samples[samples.Count - 1], samples[0]);
            if (totalLength <= 0.0001f)
                return false;

            route.LengthMeters = totalLength;
            for (var i = 0; i < samples.Count; i++)
                route.Progress.Add(cumulative[i] / totalLength);

            for (var i = 0; i < controls.Count; i++)
                anchorProgress[i + 1] = ProjectProgressOnRoute(route, controls[i]);
            return true;
        }

        private static RaceSplineRoute BuildBakedBranchRoute(Transform routeTransform, float startProgress, float endProgress)
        {
            if (!TryReadBakedRoute(routeTransform, out var samples, out var controls, out var controlNames, out _))
                return null;

            var cumulative = new float[samples.Count];
            for (var i = 1; i < samples.Count; i++)
                cumulative[i] = cumulative[i - 1] + Vector3.Distance(samples[i - 1], samples[i]);
            var totalLength = cumulative[cumulative.Length - 1];
            if (totalLength <= 0.0001f)
                return null;

            var mappedEndProgress = endProgress;
            if (mappedEndProgress <= startProgress)
                mappedEndProgress += 1f;

            var route = new RaceSplineRoute();
            route.Closed = false;
            route.Baked = true;
            route.Samples.AddRange(samples);
            route.Controls.AddRange(controls);
            route.ControlNames.AddRange(controlNames);
            for (var i = 0; i < samples.Count; i++)
                route.Progress.Add(Mathf.Lerp(startProgress, mappedEndProgress, cumulative[i] / totalLength));
            return route;
        }

        private static bool TryReadBakedRoute(Transform routeTransform, out List<Vector3> samples, out List<Vector3> controls, out List<string> controlNames, out bool closed)
        {
            samples = new List<Vector3>();
            controls = new List<Vector3>();
            controlNames = new List<string>();
            closed = false;

            Transform samplesRoot = null;
            Transform pointsRoot = null;
            for (var i = 0; i < routeTransform.childCount; i++)
            {
                var child = routeTransform.GetChild(i);
                if (string.Equals(child.name, "Samples", StringComparison.Ordinal))
                    samplesRoot = child;
                else if (string.Equals(child.name, "Points", StringComparison.Ordinal))
                    pointsRoot = child;
                else if (string.Equals(child.name, "Closed", StringComparison.Ordinal))
                    closed = true;
            }

            if (samplesRoot == null || samplesRoot.childCount < 2)
                return false;

            for (var i = 0; i < samplesRoot.childCount; i++)
                samples.Add(samplesRoot.GetChild(i).position);

            if (pointsRoot != null)
            {
                for (var i = 0; i < pointsRoot.childCount; i++)
                {
                    controls.Add(pointsRoot.GetChild(i).position);
                    controlNames.Add(routeTransform.name + " / Point " + (i + 1));
                }
            }
            return true;
        }

        private static float ProjectProgressOnRoute(RaceSplineRoute route, Vector3 position)
        {
            var bestDistanceSquared = float.MaxValue;
            var bestProgress = 0f;
            var segmentCount = route.Closed ? route.Samples.Count : route.Samples.Count - 1;
            for (var i = 0; i < segmentCount; i++)
            {
                var next = i + 1;
                if (next >= route.Samples.Count)
                    next = 0;
                var from = route.Samples[i];
                var to = route.Samples[next];
                var segment = to - from;
                var lengthSquared = segment.sqrMagnitude;
                if (lengthSquared <= 0.000001f)
                    continue;
                var t = Mathf.Clamp01(Vector3.Dot(position - from, segment) / lengthSquared);
                var closest = from + segment * t;
                var distanceSquared = (position - closest).sqrMagnitude;
                if (distanceSquared >= bestDistanceSquared)
                    continue;
                var fromProgress = route.Progress[i];
                var toProgress = next == 0 && route.Closed ? 1f : route.Progress[next];
                bestDistanceSquared = distanceSquared;
                bestProgress = Mathf.Repeat(Mathf.Lerp(fromProgress, toProgress, t), 1f);
            }
            return bestProgress;
        }

        private static bool IsBakedMainRaceSplineName(string name)
        {
            if (string.IsNullOrWhiteSpace(name))
                return false;
            var normalized = name.Replace(" ", string.Empty).Replace("_", string.Empty).Replace("-", string.Empty);
            return string.Equals(normalized, "RaceSpline", StringComparison.OrdinalIgnoreCase)
                || string.Equals(normalized, "RevlineSpline", StringComparison.OrdinalIgnoreCase);
        }

        private static bool TryParseBakedBranchSplineName(string name, out string branch, out int startIndex, out int endIndex)
        {
            branch = string.Empty;
            startIndex = -1;
            endIndex = -1;
            if (string.IsNullOrWhiteSpace(name))
                return false;

            var normalized = name.Replace(" ", string.Empty).Replace("-", "_");
            string suffix;
            if (normalized.StartsWith("RaceSpline", StringComparison.OrdinalIgnoreCase))
                suffix = normalized.Substring(10);
            else if (normalized.StartsWith("RevlineSpline", StringComparison.OrdinalIgnoreCase))
                suffix = normalized.Substring(13);
            else
                return false;

            suffix = suffix.Trim('_');
            if (suffix.Length < 5)
                return false;

            var parts = suffix.Split(new[] { '_' }, StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length == 3 && parts[0].Length == 1 && char.IsLetter(parts[0][0]))
            {
                branch = char.ToUpperInvariant(parts[0][0]).ToString();
                return int.TryParse(parts[1], out startIndex) && startIndex > 0
                    && int.TryParse(parts[2], out endIndex) && endIndex > 0 && endIndex != startIndex;
            }

            var branchEnd = 0;
            while (branchEnd < suffix.Length && char.IsLetter(suffix[branchEnd]))
                branchEnd++;
            if (branchEnd != 1)
                return false;
            branch = char.ToUpperInvariant(suffix[0]).ToString();
            var numeric = suffix.Substring(branchEnd).Trim('_');
            var numericParts = numeric.Split(new[] { '_' }, StringSplitOptions.RemoveEmptyEntries);
            return numericParts.Length == 2
                && int.TryParse(numericParts[0], out startIndex) && startIndex > 0
                && int.TryParse(numericParts[1], out endIndex) && endIndex > 0 && endIndex != startIndex;
        }

        private void TryBuildRaceSplineRoute(SortedDictionary<int, Dictionary<string, Transform>> points, string branch, int loopSpan)
        {
            var controls = new List<Vector3>();
            var controlNames = new List<string>();
            var controlIndexes = new List<int>();
            foreach (var entry in points)
            {
                var pointsAtIndex = entry.Value;
                Transform point = null;
                var pointBranch = branch;
                if (!string.IsNullOrEmpty(branch))
                    pointsAtIndex.TryGetValue(branch, out point);
                if (point == null)
                {
                    pointsAtIndex.TryGetValue(string.Empty, out point);
                    pointBranch = string.Empty;
                }
                if (point == null)
                    continue;
                controls.Add(point.position);
                controlNames.Add(point.name);
                controlIndexes.Add(entry.Key);
            }
            if (controls.Count >= 2)
                _raceSplineRoutes.Add(BuildRaceSplineRoute(controls, controlNames, controlIndexes, loopSpan));
        }

        private static RaceSplineRoute BuildRaceSplineRoute(List<Vector3> controls, List<string> controlNames = null, List<int> controlIndexes = null, int loopSpan = 0)
        {
            var route = new RaceSplineRoute();
            if (controls == null || controls.Count < 2)
                return route;

            route.Controls.AddRange(controls);
            if (controlNames != null && controlNames.Count == controls.Count)
                route.ControlNames.AddRange(controlNames);

            var useIndexedProgress = controlIndexes != null && controlIndexes.Count == controls.Count && loopSpan > 0;
            const int samplesPerSegment = 16;
            for (var i = 0; i < controls.Count; i++)
            {
                var p0 = controls[(i - 1 + controls.Count) % controls.Count];
                var p1 = controls[i];
                var p2 = controls[(i + 1) % controls.Count];
                var p3 = controls[(i + 2) % controls.Count];
                var segmentSamples = new Vector3[samplesPerSegment + 1];
                var segmentLengths = new float[samplesPerSegment + 1];
                segmentSamples[0] = p1;
                for (var sample = 1; sample <= samplesPerSegment; sample++)
                {
                    var t = sample / (float)samplesPerSegment;
                    segmentSamples[sample] = CatmullRom(p0, p1, p2, p3, t);
                    segmentLengths[sample] = segmentLengths[sample - 1] + Vector3.Distance(segmentSamples[sample - 1], segmentSamples[sample]);
                }

                var segmentLength = segmentLengths[samplesPerSegment];
                var fromIndex = useIndexedProgress ? controlIndexes[i] : i;
                var nextControl = (i + 1) % controls.Count;
                var toIndex = useIndexedProgress ? controlIndexes[nextControl] : nextControl;
                var span = useIndexedProgress ? loopSpan : controls.Count;
                if (nextControl == 0 || toIndex <= fromIndex)
                    toIndex += span;

                for (var sample = 0; sample < samplesPerSegment; sample++)
                {
                    route.Samples.Add(segmentSamples[sample]);
                    var localProgress = segmentLength > 0.0001f ? segmentLengths[sample] / segmentLength : sample / (float)samplesPerSegment;
                    route.Progress.Add(Mathf.Repeat(Mathf.Lerp(fromIndex, toIndex, localProgress) / span, 1f));
                }
            }

            var routeLength = 0f;
            if (route.Samples.Count >= 2)
            {
                for (var i = 1; i < route.Samples.Count; i++)
                    routeLength += Vector3.Distance(route.Samples[i - 1], route.Samples[i]);
                if (route.Closed)
                    routeLength += Vector3.Distance(route.Samples[route.Samples.Count - 1], route.Samples[0]);
            }
            route.LengthMeters = routeLength;
            return route;
        }

        internal static bool TryParseRaceSplinePoint(string name, out int index, out string branch)
        {
            index = -1;
            branch = string.Empty;
            if (string.IsNullOrEmpty(name))
                return false;

            var normalized = name.Trim();
            string suffix;
            if (normalized.StartsWith("RaceSplinePoint", StringComparison.OrdinalIgnoreCase))
                suffix = normalized.Substring(15);
            else if (normalized.StartsWith("RaceSpline", StringComparison.OrdinalIgnoreCase))
                suffix = normalized.Substring(10);
            else if (normalized.StartsWith("SP", StringComparison.OrdinalIgnoreCase))
                suffix = normalized.Substring(2);
            else
                return false;

            suffix = suffix.Trim(' ', '_', '-');
            var digitCount = 0;
            while (digitCount < suffix.Length && char.IsDigit(suffix[digitCount]))
                digitCount++;
            if (digitCount == 0 || !int.TryParse(suffix.Substring(0, digitCount), out index) || index < 0)
                return false;

            var branchSuffix = suffix.Substring(digitCount).Trim(' ', '_', '-');
            if (branchSuffix.Length > 0)
            {
                if (branchSuffix.Length != 1 || !char.IsLetter(branchSuffix[0]))
                    return false;
                branch = char.ToUpperInvariant(branchSuffix[0]).ToString();
            }
            return true;
        }

        private static Vector3 CatmullRom(Vector3 p0, Vector3 p1, Vector3 p2, Vector3 p3, float t)
        {
            var t2 = t * t;
            var t3 = t2 * t;
            return 0.5f * ((2f * p1) + (-p0 + p2) * t + (2f * p0 - 5f * p1 + 4f * p2 - p3) * t2 + (-p0 + 3f * p1 - 3f * p2 + p3) * t3);
        }

        private float GetRaceSplineProgress(Vector3 position, out string splinePointName)
        {
            splinePointName = string.Empty;
            var airborne = _car != null && _car.AllWheelsOffGround;
            if (_raceSplineAirborne && !airborne)
                _raceSplineLastProgress = -1f;
            _raceSplineAirborne = airborne;
            var bestScore = float.MaxValue;
            var bestProgress = -1f;
            var bestTangent = Vector3.zero;
            var bestRouteIndex = -1;
            RaceSplineRoute bestRoute = null;
            RaceSplineRoute currentRoute = null;
            var currentDistanceSquared = float.MaxValue;
            var currentProgress = -1f;
            var currentTangent = Vector3.zero;
            var hasLastProgress = _currentRaceSplineRouteIndex >= 0 && _raceSplineLastProgress >= 0f;
            for (var routeIndex = 0; routeIndex < _raceSplineRoutes.Count; routeIndex++)
            {
                var route = _raceSplineRoutes[routeIndex];
                if (route.Samples.Count < 2 || route.Progress.Count != route.Samples.Count)
                    continue;

                var routeBestDistanceSquared = float.MaxValue;
                var routeBestProgress = -1f;
                var routeBestTangent = Vector3.zero;
                var routeContinuousDistanceSquared = float.MaxValue;
                var routeContinuousProgress = -1f;
                var routeContinuousTangent = Vector3.zero;
                var segmentCount = route.Closed ? route.Samples.Count : route.Samples.Count - 1;
                for (var i = 0; i < segmentCount; i++)
                {
                    var next = i + 1;
                    if (next >= route.Samples.Count)
                        next = 0;
                    var from = route.Samples[i];
                    var to = route.Samples[next];
                    var segment = to - from;
                    var lengthSquared = segment.sqrMagnitude;
                    if (lengthSquared <= 0.000001f)
                        continue;
                    var t = Mathf.Clamp01(Vector3.Dot(position - from, segment) / lengthSquared);
                    var closest = from + segment * t;
                    var distanceSquared = (position - closest).sqrMagnitude;
                    var beatsBest = distanceSquared < routeBestDistanceSquared;
                    var beatsContinuous = hasLastProgress && distanceSquared < routeContinuousDistanceSquared;
                    if (!beatsBest && !beatsContinuous)
                        continue;

                    var fromProgress = route.Progress[i];
                    var toProgress = next == 0 && route.Closed ? 1f : route.Progress[next];
                    var segmentProgress = Mathf.Repeat(Mathf.Lerp(fromProgress, toProgress, t), 1f);
                    if (beatsBest)
                    {
                        routeBestDistanceSquared = distanceSquared;
                        routeBestProgress = segmentProgress;
                        routeBestTangent = segment.normalized;
                    }
                    if (!beatsContinuous)
                        continue;
                    var progressDelta = Mathf.Abs(segmentProgress - _raceSplineLastProgress);
                    if (progressDelta > 0.5f)
                        progressDelta = 1f - progressDelta;
                    if (progressDelta > RaceSplineProgressContinuityLimit)
                        continue;
                    routeContinuousDistanceSquared = distanceSquared;
                    routeContinuousProgress = segmentProgress;
                    routeContinuousTangent = segment.normalized;
                }

                if (routeBestProgress < 0f)
                    continue;
                if (routeContinuousProgress >= 0f && routeContinuousDistanceSquared <= RaceSplineRouteReleaseDistanceSquared)
                {
                    routeBestDistanceSquared = routeContinuousDistanceSquared;
                    routeBestProgress = routeContinuousProgress;
                    routeBestTangent = routeContinuousTangent;
                }
                if (routeIndex == _currentRaceSplineRouteIndex)
                {
                    currentRoute = route;
                    currentDistanceSquared = routeBestDistanceSquared;
                    currentProgress = routeBestProgress;
                    currentTangent = routeBestTangent;
                }
                var score = routeBestDistanceSquared;
                if (_currentRaceSplineRouteIndex >= 0 && routeIndex != _currentRaceSplineRouteIndex)
                    score += RaceSplineRouteSwitchPenaltySquared;
                if (score >= bestScore)
                    continue;

                bestScore = score;
                bestProgress = routeBestProgress;
                bestTangent = routeBestTangent;
                bestRoute = route;
                bestRouteIndex = routeIndex;
            }

            if (currentRoute != null && bestRouteIndex >= 0 && bestRouteIndex != _currentRaceSplineRouteIndex && currentDistanceSquared <= RaceSplineRouteReleaseDistanceSquared)
            {
                var now = Time.unscaledTime;
                if (_raceSplineCandidateRouteIndex != bestRouteIndex)
                {
                    _raceSplineCandidateRouteIndex = bestRouteIndex;
                    _raceSplineCandidateSince = now;
                }
                if (now - _raceSplineCandidateSince < RaceSplineRouteSwitchDelay)
                {
                    bestRoute = currentRoute;
                    bestRouteIndex = _currentRaceSplineRouteIndex;
                    bestProgress = currentProgress;
                    bestTangent = currentTangent;
                }
            }
            else
                _raceSplineCandidateRouteIndex = -1;

            _currentRaceSplineTangent = bestTangent;
            if (bestRouteIndex >= 0)
                _currentRaceSplineRouteIndex = bestRouteIndex;
            if (bestProgress >= 0f)
                _raceSplineLastProgress = bestProgress;

            if (bestRoute != null && bestRoute.ControlNames.Count == bestRoute.Controls.Count && bestRoute.Controls.Count > 0)
            {
                var nearestControlDistanceSquared = float.MaxValue;
                for (var i = 0; i < bestRoute.Controls.Count; i++)
                {
                    var distanceSquared = (position - bestRoute.Controls[i]).sqrMagnitude;
                    if (distanceSquared >= nearestControlDistanceSquared)
                        continue;
                    nearestControlDistanceSquared = distanceSquared;
                    splinePointName = bestRoute.ControlNames[i];
                }
            }

            return bestProgress;
        }

        private void UpdateTimeTrialRaceSplinePoint()
        {
            if (_car == null)
                return;
            var trackProgress = GetRaceSplineProgress(_car.transform.position, out var splinePointName);
            _car.SetCurrentRaceSplinePoint(splinePointName);
            UpdateWrongWayState(trackProgress);
        }
    }
}
